# Konzept: Einstellbare Berechtigungen (Permissions) je Mandant

Status: Entwurf zur Diskussion · Stand: 2026-12-10 · Basis: `main` (nach UV-71 bis UV-78, Release 1.11.1)
Bezug: `konzept-multi-tenant-saas.md` (ADR-3, F3, F4, F6), `konzept-multi-tenant-saas-update.md`

> Dieses Dokument ändert keinen Code. Alle Aussagen zum Ist-Zustand stammen aus dem Code (Dateipfade angegeben).
> Was nicht vollständig geprüft wurde, steht in Kapitel 12.

---

## 1. Kurzfassung

**Ziel.** Statt drei fest verdrahteter Rollen (`ADMIN`, `USER`, `FINANCIAL_MANAGER`) soll jeder Verein **eigene Rollen definieren**
und je Rolle **einstellen können, was sie darf**. Bestehende Installationen und Logins laufen nach dem Update unverändert weiter.

**Entscheidungen (Begründung in Kapitel 4):**

| # | Entscheidung | Kurz |
|---|---|---|
| 1 | Modell | Eigenes Modell: **Permission-Katalog im Code**, **Rollen und Rollen-Rechte als mandantenbezogene Daten**. Kein `AspNetRoles`. |
| 2 | Zuordnung | Zunächst **eine Rolle je Benutzer** (`Users.role_id`). Mehrfachrollen und Einzelrechte sind eine spätere Erweiterung. |
| 3 | Prüfung | Attribut `[HasPermission("…")]` über einen eigenen `IAuthorizationPolicyProvider`. Dazu ein Service `IPermissionChecker` für Inline-Prüfungen im Code. |
| 4 | Auswertung | Rechte stehen **nicht im JWT**. Sie werden bei jeder Anfrage aus einem Cache gelesen, der über eine **Rollenversion** ungültig wird. Rechteänderungen wirken sofort. |
| 5 | Einordnung | **Capabilities (Edition, Tarif) stehen über Permissions.** Ein Recht, dessen Funktion für den Mandanten abgeschaltet ist, greift nicht. |
| 6 | Reihenfolge | Nach der Härtung (F4b-A), **vor** ASP.NET Core Identity (F3). Das Modell ist unabhängig von Identity und fasst `Users` nur um eine Spalte an. |
| 7 | Kompatibilität | Additive Migration (Expand/Contract). Die Systemrollen bilden das heutige Verhalten **exakt** nach. Alte `Roles=`-Attribute laufen während der Umstellung parallel. |

---

## 2. Ist-Stand

### 2.1 Rollenmodell

| Aspekt | Ist | Fundstelle |
|---|---|---|
| Rollen | Enum `UserRole { ADMIN, USER, FINANCIAL_MANAGER }`, eine Rolle je Benutzer, Spalte `Users.role` | `UniVerein.DAL/Entities/Enums/UserRole.cs`, `UserEntity.cs` |
| Prüfung | 55 Attribute `[Authorize(Roles = …)]` in den Controllern | `UniVerein.Api/Controllers/*` |
| Inline-Prüfungen | `_isAdmin` / `_isPrivileged` / `IsAdmin()` in `ReceiptsController`, `MembersController`, `CalendarEventsController`, `ContributionsController`, `IncomeController`, `CalendarFeedController`; `IbanMasking.IsPrivileged` | siehe 5.2 |
| Token | JWT mit Claim `role`, im Cookie `uv_auth` oder als Bearer | `Services/JwtService.cs` |
| Token-Prüfung | `OnTokenValidated` parst die Rolle per `Enum.TryParse` und verlangt `u.Role == role` **und** `session_version`. Eine Rollenänderung macht alte Tokens ungültig. | `Startup.cs` (Zeilen 129 bis 155) |
| Benutzerverwaltung | `UsersController`: Rolle beim Anlegen/Ändern, Schutz „eigene Rolle nicht ändern“ | `Controllers/UsersController.cs` |
| Setup | `SetupController` legt den ersten Benutzer mit `Role = ADMIN` an | `Controllers/SetupController.cs` |
| Frontend | Rollenprüfungen in rund 19 Dateien (`api.ts`, `types.ts`, `SidebarContent`, `UserManagement`, `Members`, `Receipts`, `Income`, `Calendar`, `Dashboard` u. a.) | `frontend/src` |

### 2.2 Faktische Rechte heute (aus den Attributen abgeleitet)

* **ADMIN:** alles.
* **FINANCIAL_MANAGER:** Beitragspläne, Beitragszahlungen (bezahlt markieren, löschen), SEPA-Export, Einnahmen und Einnahmekategorien,
  Belegkategorien, alle Belege sehen/bezahlen/exportieren, Finanzanalyse, EÜR-Export, Spendenquittungen, IBAN unmaskiert.
* **USER:** alles mit nacktem `[Authorize]`: Mitglieder lesen, anlegen, ändern, (weich) löschen; Selbstanmeldungen prüfen; Mails senden;
  Kalender; eigene Belege anlegen und bearbeiten; Beiträge und Einnahmen **lesen**.

Das ist wichtig für die Migration: Die Systemrollen müssen dieses Verhalten **genau** abbilden, auch dort, wo es überraschend ist
(ein `USER` darf Mitglieder anlegen und löschen und E-Mails an alle senden). Wer das einschränken will, tut es nach der Migration bewusst in der Oberfläche.

### 2.3 Mandantenfähigkeit (Stand UV-71)

`TenantScopedEntity`, benannte Filter `TENANT`/`SOFT_DELETE`, Claim `tenant_id` im Token, `ForEachTenantAsync`, `TenantIsolationTests`.
Offen (laut Update-Dokument): Schreibwächter gegen fremde `tenant_id`, 38 `Find`/`FindAsync`-Aufrufe, feste GUIDs, Mandantenerkennung für öffentliche Endpunkte.
Die neuen Rollen-Tabellen hängen an genau diesem Mechanismus und müssen deshalb **nach** der Härtung (F4b-A) kommen oder sie mit abdecken.

---

## 3. Zielbild und Anforderungen

* **B1** Ein Verein kann Rollen anlegen, umbenennen, löschen und je Rolle Rechte aus einem festen Katalog an- und abwählen.
* **B2** Jeder geschützte Endpunkt und jede Inline-Prüfung hängt an **einem benannten Recht**, nicht an einem Rollennamen.
* **B3** Bestehende Benutzer behalten nach dem Update dieselben Rechte wie vorher. Kein erneutes Einrichten, keine Datenmigration von Hand.
* **B4** Passwörter, 2FA, Recovery-Codes, Cookie und Bearer-Token bleiben gültig. Höchstens einmaliges Neuanmelden.
* **B5** Rechte und Rollen sind **mandantenbezogen**. Kein Mandant sieht, ändert oder nutzt Rollen eines anderen (auch nicht per manipulierter GUID).
* **B6** Funktionen, die für einen Mandanten abgeschaltet sind (Backup im Managed-Betrieb, tarifabhängige Funktionen), sind **nicht** durch Rechte freischaltbar.
* **B7** Ein Verein kann sich nicht aussperren (immer mindestens ein Benutzer mit Recht zur Rollen- und Benutzerverwaltung).
* **B8** Rechte- und Rollenänderungen sind im Audit-Log nachvollziehbar.
* **B9** Das Frontend blendet Funktionen anhand der Rechte aus; die **Durchsetzung** liegt ausschließlich im Backend.

Nicht-Ziele: Rechte je einzelnem Datensatz (z. B. „nur Mitglieder der Gruppe X“), mehrstufige Freigabe-Workflows, mandantenübergreifende Rollen.

---

## 4. Architekturentscheidungen

### ADR-P1: Eigenes Modell statt `AspNetRoles`

`AspNetRoles` hat keine `tenant_id`, der normalisierte Rollenname ist standardmäßig **global** eindeutig, und Identity kennt keinen Rechtekatalog
(Rollen sind nur Namen, Claims hängen lose daran). Zwei Vereine mit einer Rolle „Kassenwart“ würden kollidieren oder bräuchten Namenspräfixe.
Ein eigenes Modell mit `tenant_id` nutzt den vorhandenen Mandantenfilter, ist einfacher zu testen und von der Identity-Umstellung (F3) unabhängig.
**Folge:** ADR-3 Punkt 3 und F3 S9 („Rollen als Identity-Rollen, optional“) entfallen und werden durch dieses Konzept ersetzt.

### ADR-P2: Katalog im Code, Zuordnung in der Datenbank

Nur der Code weiß, was ein Endpunkt prüft. Deshalb ist der Katalog eine Klasse mit Konstanten (`Permissions.Members.Write` …) samt Metadaten
(Gruppe, Anzeigename, Beschreibung, Abhängigkeiten, Capability). Die Datenbank speichert nur Paare (Rolle, Rechtschlüssel).
Unbekannte Schlüssel in der Datenbank (z. B. nach Downgrade) werden ignoriert und beim nächsten Start geloggt. Neue Rechte in einem Release
werden den Systemrollen durch eine **Release-Migration** zugewiesen, nie automatisch an benutzerdefinierte Rollen (Sicherheitsstandard: neue Rechte sind aus).

### ADR-P3: Rechte nicht im Token

Rechte im JWT würden das Token aufblähen und Änderungen erst nach Ablauf (8 h) wirksam machen. `OnTokenValidated` fragt **bereits bei jeder
Anfrage** die Datenbank ab (`Users.AnyAsync(...)`). Diese Abfrage wird zu einer einzigen Abfrage erweitert, die Benutzer, `role_id`, `session_version` **und** `Roles.version` liefert.
Die Rechtemenge liegt in einem `IMemoryCache` mit Schlüssel `(tenantId, roleId, roleVersion)`. Eine Änderung an der Rolle erhöht `version`, der nächste Request lädt neu.
Das funktioniert ohne Verteilung auch mit mehreren Instanzen (F15), weil die Version aus der Datenbank kommt und der Cache nur den Aufbau der Menge spart.
**Nebeneffekt:** Das Token muss bei Rollenwechsel nicht mehr ungültig werden. Rechte gelten sofort, ohne Neuanmeldung.

### ADR-P4: Eine Rolle je Benutzer, Erweiterung vorbereitet

`Users.role_id` (Pflicht). Das deckt die genannten Anwendungsfälle (Vorstand, Kassenwart, Schriftführer, Mitglied) ab und hält Oberfläche und Prüfungen einfach.
Die Prüfung läuft über `IPermissionChecker`, nicht über die Spalte. Ein späterer Wechsel auf `UserRoles` (n:m) oder Einzelrechte je Benutzer (`UserPermissions` mit Erlauben/Verbieten)
ändert nur den Lader, nicht die Controller. Verbote (Deny) werden vorerst **nicht** unterstützt, weil sie die Nachvollziehbarkeit erschweren.

### ADR-P5: Capability schlägt Permission

Effektives Recht = **Capability des Mandanten aktiv** UND **Recht in der Rolle**. Jedes Recht im Katalog kann eine `RequiredCapability` tragen
(z. B. `system.backup` verlangt `backup`). Fehlt die Capability, wird das Recht aus der effektiven Menge entfernt und im Rollen-Editor ausgegraut.
Bis F1 (Edition/Capabilities) existiert, ist die Capability-Prüfung ein No-op-Interface (`ICapabilityGate`, Standard „alles an“).

### ADR-P6: Schutz vor Rechteausweitung und Aussperrung

1. Wer eine Rolle bearbeitet oder einem Benutzer zuweist, darf **nur Rechte vergeben, die er selbst besitzt** (Teilmengenregel). Ausnahme: Systemrolle „Administrator“ besitzt das Recht `roles.manage_all`.
2. Die Systemrolle `ADMIN` ist nicht löschbar und verliert nie `users.manage` und `roles.manage`.
3. Es muss immer mindestens **ein aktiver Benutzer** mit `users.manage` und `roles.manage` existieren (Prüfung beim Ändern/Löschen von Benutzern und Rollen).
4. Eigene Rolle ändern bleibt verboten (wie heute in `UsersController`).
5. Das Recht, Rechte zu vergeben (`roles.manage`), ist selbst ein gewöhnliches Recht, aber im Rollen-Editor mit Warnhinweis versehen.

---

## 5. Datenmodell und Katalog

### 5.1 Tabellen (alle mandantenbezogen, erben `TenantScopedEntity`)

```
Roles
  id            uuid  PK
  tenant_id     uuid  FK Tenants
  name          varchar(50)         unique (tenant_id, normalized_name)   (nur nicht gelöschte)
  description   varchar(200) null
  system_key    varchar(30)  null   'ADMIN' | 'USER' | 'FINANCIAL_MANAGER' (null = benutzerdefiniert)
  is_system     bool                Systemrollen: nicht löschbar, Name änderbar, system_key fest
  version       int                 wird bei jeder Rechteänderung erhöht
  created_at, deleted_at            (Soft Delete wie bei den übrigen Stammdaten)

RolePermissions
  tenant_id     uuid
  role_id       uuid
  permission    varchar(80)         Katalogschlüssel, z. B. 'members.write'
  PK (role_id, permission)
  FK (tenant_id, role_id) -> Roles (tenant_id, id)      zusammengesetzter Fremdschlüssel

Users (Änderung)
  role_id       uuid  null -> später NOT NULL     FK (tenant_id, role_id) -> Roles (tenant_id, id)
  role          bleibt zunächst bestehen (Expand/Contract, siehe Kapitel 9)
```

Der **zusammengesetzte Fremdschlüssel** mit `tenant_id` ist Pflicht: Er macht es auf Datenbankebene unmöglich, dass ein Benutzer eine Rolle eines
anderen Mandanten trägt, selbst wenn Anwendungscode oder Filter versagen (siehe F6 S8 im Hauptkonzept).
`Roles` braucht dafür einen zusätzlichen Unique-Index `(tenant_id, id)`.

Das Modell wird mit der Klassenkonvention des Projekts umgesetzt (eine Klasse je Datei, keine Records): `RoleEntity`, `RolePermissionEntity`.

### 5.2 Permission-Katalog (Entwurf)

Schlüssel `bereich.aktion`. Spalte „Heute“ zeigt, wer das Recht faktisch hat (A = ADMIN, F = FINANCIAL_MANAGER, U = USER, „alle“ = jeder Angemeldete).
**Dies ist ein Entwurf aus den Attributen.** Die Feinaufteilung bei Belegen und Kalender muss im Inventarschritt (S0) gegen die Inline-Prüfungen verifiziert werden.

| Bereich | Recht | Bedeutung | Heute |
|---|---|---|---|
| Mitglieder | `members.read` | Liste, Details, Anzahl | alle |
| | `members.create` | Anlegen | alle |
| | `members.update` | Ändern | alle |
| | `members.delete` | Weich löschen | alle |
| | `members.view_deleted` | Gelöschte sehen | A |
| | `members.restore` | Wiederherstellen | A |
| | `members.purge` | Endgültig löschen (heute: Löschen durch ADMIN ist endgültig) | A |
| | `members.view_iban` | IBAN unmaskiert sehen/ändern | A, F |
| | `members.import` / `members.export` | CSV-Import und -Export (`ImportController`) | A |
| | `member_categories.manage` | Mitgliedskategorien pflegen (Lesen: alle) | A |
| Selbstanmeldung | `enrollments.review` | Anträge ansehen, bearbeiten, annehmen, ablehnen | alle |
| | `enrollments.settings` | Formular, Rechtstext, Einbettung | A |
| Beiträge | `contributions.read` | Offene und bezahlte Beiträge, Info | alle |
| | `contributions.manage` | Als bezahlt markieren, löschen | A, F |
| | `contributions.restore` | Wiederherstellen | A |
| | `contribution_plans.manage` | Beitragspläne (Lesen: alle) | A, F |
| | `sepa.export` | SEPA-Lastschrift-Export und Historie | A, F |
| Belege | `receipts.own` | Eigene Belege anlegen, ändern, löschen (solange offen) | alle |
| | `receipts.manage_all` | Alle Belege sehen/ändern, Zahlart setzen | A, F |
| | `receipts.pay` | Als bezahlt markieren (vergibt Buchungsnummer) | A, F |
| | `receipts.export` | ZIP/CSV-Export | A, F |
| | `receipts.restore` / `receipts.purge` | Wiederherstellen / endgültig löschen | A |
| | `receipt_categories.manage` | Belegkategorien | A, F |
| Einnahmen | `income.read` | Übersicht, Jahre, Summen | alle |
| | `income.manage` | Anlegen, ändern, bezahlt, löschen | A, F |
| | `income.restore` | Wiederherstellen | A |
| | `income_categories.manage` | Einnahmekategorien | A, F |
| Finanzen | `finance.analytics` | Finanzanalyse | A, F |
| | `finance.eur_export` | EÜR-Export | A, F |
| | `acknowledgements.issue` | Zuwendungsbestätigungen erstellen | A, F |
| Kalender | `calendar.read` | Termine ansehen (Sichtbarkeit je Termin bleibt) | alle |
| | `calendar.create` | Termine anlegen | alle |
| | `calendar.manage_all` | Fremde Termine sehen, ändern, löschen (heute `_isAdmin`) | A |
| | `calendar.categories.manage` | Kalenderkategorien | A |
| | `calendar.settings.manage` | Öffentlicher Kalender, Einstellungen | A |
| Mail | `mail.send` | Empfänger abfragen, Mails senden | alle |
| | `mail.settings.manage` | SMTP/IMAP, Testmail | A |
| Vereinsdaten | `settings.creditor.manage` | Gläubiger-ID, IBAN, Vereinsdaten | A |
| | `settings.web.manage` | Seitenname, Logo, Selbstanmeldung ein/aus | A |
| | `settings.links.manage` | Navigationslinks | A |
| Benutzer | `users.manage` | Benutzer anlegen, ändern, löschen, 2FA zurücksetzen | A |
| | `roles.manage` | Rollen und Rechte bearbeiten (neu) | – |
| System | `audit.read` | Audit-Log | A |
| | `system.backup` | Backup und Restore (Capability `backup`) | A |
| | `system.updates.view` | Hinweis auf neue Version | A |

**Kein Recht, nur Anmeldung:** eigenes Konto und Passwort, eigene 2FA, eigene Benachrichtigungen und Einstellungen, eigener Kalender-Feed, Logout.
Diese Endpunkte behalten das nackte `[Authorize]`.

**Abhängigkeiten.** Der Katalog kennt `Requires`-Beziehungen (z. B. `members.update` verlangt `members.read`; `receipts.pay` verlangt `receipts.manage_all`).
Der Rollen-Editor wählt Abhängigkeiten automatisch mit an und verhindert inkonsistente Mengen; das Backend normalisiert beim Speichern.

**Eigene vs. alle Datensätze.** Das heutige Muster „Benutzer sieht/ändert nur seine eigenen Belege“ (`receipt.UserId != _currentUserId`)
wird als Paar `receipts.own` / `receipts.manage_all` abgebildet, nicht als Datensatzregel. Das ist bewusst klein gehalten.

### 5.3 Systemrollen und Standardzuordnung

Je Mandant werden drei Systemrollen angelegt (`system_key` = bisheriger Enum-Name). Die Zuordnung entspricht der Spalte „Heute“ oben:
`ADMIN` bekommt **alle** Rechte (und automatisch jedes künftig neue), `FINANCIAL_MANAGER` und `USER` die in der Tabelle mit F bzw. „alle“ markierten.
`ADMIN` ist nicht abwählbar vollständig: Das Recht-Set wird zur Laufzeit als „Katalog komplett“ aufgelöst, damit neue Rechte nie versehentlich fehlen und der Admin nie ausgesperrt wird.

---

## 6. Laufzeit

### 6.1 Prüfung im Controller

```csharp
[HttpPost("{id}")]
[HasPermission(Permissions.Contributions.Manage)]
public async Task<IActionResult> MarkAsPaidAsync(...)
```

* `HasPermissionAttribute : AuthorizeAttribute` erzeugt eine Policy-Zeichenfolge `perm:contributions.manage`.
* `PermissionPolicyProvider : IAuthorizationPolicyProvider` baut daraus eine Policy mit `PermissionRequirement`.
* `PermissionAuthorizationHandler` fragt `IPermissionChecker` (Scoped), der die Rechtemenge der aktuellen Anfrage hält.
* Mehrere Rechte am Endpunkt bedeuten UND. ODER wird nur in Ausnahmefällen über eine eigene Policy im Code ausgedrückt.

### 6.2 Inline-Prüfungen

`IPermissionChecker.Has(string permission)` ersetzt `_isAdmin`, `_isPrivileged`, `IsAdmin()` und `IbanMasking.IsPrivileged`.
Die Konstruktoren der Controller, die heute `ClaimTypes.Role` aus dem `HttpContext` lesen, bekommen den Checker injiziert.
`CalendarService.CanView/CanEdit/CanDelete/VisibleTo(…, isAdmin)` erhalten `bool canManageAll` (aus `calendar.manage_all`) statt `isAdmin`.

### 6.3 Token und Sitzung

* `JwtService` stellt weiter aus. Das Token trägt `sub`, `tenant_id`, `session_version`. Der Claim `role` bleibt in der Übergangszeit (Name der Systemrolle bzw. der Rolle, rein informativ).
* `OnTokenValidated`: eine Abfrage `Users` ⟶ `Roles`; gültig, wenn Benutzer existiert, `session_version` passt und `Roles.deleted_at == null`.
  Die Bedingung `u.Role == role` entfällt. Der Rollenclaim wird **nicht mehr** gegen die Datenbank verglichen; ältere Tokens bleiben gültig (wichtig für B4).
* Rechte sofort wirksam: Die Rechtemenge kommt pro Anfrage aus dem Cache (Schlüssel enthält `Roles.version`).

### 6.4 API für das Frontend

* `GET /auth/session` liefert zusätzlich `permissions: string[]` und `roleName` (bisheriges Feld `role` bleibt als Systemschlüssel oder Rollenname, solange das Frontend es nutzt).
* `GET /roles`, `POST /roles`, `PATCH /roles/{id}`, `DELETE /roles/{id}`, `GET /permissions/catalog` (Katalog mit Gruppen, Texten, Abhängigkeiten, Capability-Status).
* `UserRequest`/`UserUpdateRequest`/`UserResult`: `roleId` hinzu; `role` (Enum) bleibt bis zum Contract-Schritt akzeptiert und wird auf die Systemrolle abgebildet.
* Frontend: `useAuth` bietet `can('members.write')`. Die rund 19 Dateien mit Rollenprüfung wechseln schrittweise auf `can(...)`. Neue Seite „Rollen & Rechte“ mit Matrix (Rechtegruppen × Rollen), Abhängigkeitslogik und Warnhinweisen.

### 6.5 Löschen von Rollen

Eine Rolle mit zugeordneten Benutzern kann nur gelöscht werden, wenn die Benutzer vorher umgezogen werden (Dialog „Benutzer auf Rolle X verschieben“).
Systemrollen sind nicht löschbar. Gelöschte Rollen sind Soft Delete, damit das Audit-Log lesbar bleibt.

---

## 7. Multi-Tenant

* `Roles` und `RolePermissions` erben `TenantScopedEntity` und sind durch den benannten Filter `TENANT` geschützt. Jeder Verein hat seine eigenen Systemrollen.
* **Seeding je Mandant:** Anlegen eines Mandanten (Standalone: Standardmandant beim Start; Managed: Provisioning, F8) erzeugt die drei Systemrollen **vor** dem ersten Admin-Benutzer.
  `SetupController`, `DefaultDataSeeder` und `DemoDataService` müssen die Rolle über `system_key` suchen (kein fester GUID-Eintrag, passend zu F4 S9).
* **Zusammengesetzter Fremdschlüssel** (5.1) und ein Isolationstest „Benutzer mit Rolle fremder Mandant ⇒ abgelehnt“.
* **Kein `FindAsync`** im Rollen-Code (umgeht den Mandantenfilter, siehe Update-Dokument S5). Der Analyzer aus F4b-A deckt das ab.
* **Plattform-Superuser** sind eine getrennte Identity (ADR-3 Punkt 5) und nutzen dieses Modell nicht. Support-Impersonation erzeugt ein Token mit der Rolle des Zielbenutzers oder einer Support-Rolle mit begrenzten Rechten (in F9 festzulegen).
* **Capabilities/Tarife:** Der Katalog liefert `RequiredCapability`. Der Rollen-Editor zeigt nicht verfügbare Rechte deaktiviert, die Laufzeit entfernt sie aus der effektiven Menge.
  Beispiel Managed: `system.backup` ist nie wirksam, auch nicht für `ADMIN`.
* **Öffentliche Endpunkte** (Selbstanmeldung, Kalender-Feed, `web-page-config`, Login) haben keinen Benutzer und bleiben außerhalb des Modells.
* **Datenmenge:** je Mandant ca. 3 bis 10 Rollen mit je bis zu ca. 60 Rechten. Das ist vernachlässigbar; der Cache hält pro aktiver Rolle eine kleine Menge.

---

## 8. Verhältnis zu ASP.NET Core Identity (F3)

Die Modelle sind **unabhängig**. Empfohlene Reihenfolge: F4b-A (Härtung) ⟶ **Berechtigungen** ⟶ F3 (Identity).

* Der Berechtigungsumbau fasst `Users` nur um `role_id` an. Die spätere Identity-Migration (F3 S3) ändert die Spaltenabbildung der Benutzertabelle, nicht die Rollenlogik.
* Identity liefert Benutzer, Hash, SecurityStamp, 2FA und Reset-Flows. Die Rechte bleiben davon unberührt; `IUserClaimsPrincipalFactory` (F3 S4) schreibt weiterhin `sub`, `tenant_id` und den Stamp, nicht die Rechte.
* Anpassungen am Hauptkonzept: ADR-3 Punkt 3 (Rolle bleibt Spalte) und F3 S9 (Identity-Rollen) ersetzen; F3 S5/S6 ändern sich nicht. Der SecurityStamp aus F3 S6 ersetzt `session_version`; `OnTokenValidated` ist dann an **einer** Stelle anzupassen (Query ist bereits die gemeinsame).
* Wenn F3 doch vorgezogen wird, funktioniert der Plan unverändert; nur die Reihenfolge der Migrationen auf `Users` tauscht (zwei Eingriffe statt einem zusammengefassten).

---

## 9. Migration und Kompatibilität

Grundprinzip: **Expand ⟶ Parallelbetrieb ⟶ Contract**, jeder Schritt allein auslieferbar und per Revert rückholbar. Ein Ticket, mehrere `UV-x:`-Commits auf einem Branch (kein Pull Request je Stufe).

| Stufe | Inhalt | Wirkung für Nutzer |
|---|---|---|
| **S0 Inventar und Katalogfestlegung** | Alle Endpunkte und Inline-Prüfungen listen (Skript über Endpunkt-Metadaten + `grep`), Katalog final, Rollenmatrix je Endpunkt als Charakterisierungstest festschreiben (Lücke aus F0 S1). | keine |
| **S1 Schema (additiv)** | Tabellen `Roles`, `RolePermissions`, Spalte `Users.role_id` (nullable), Unique-Indizes, zusammengesetzter FK. `RoleEntity`, `RolePermissionEntity`. | keine |
| **S2 Seeding und Backfill** | Systemrollen je Mandant anlegen (idempotent, beim Start und in der Migration), `role_id` aus `role` befüllen. Vorab-Check: Benutzer ohne gültige Rolle ⟶ Abbruch mit klarer Meldung. Danach `role_id` NOT NULL. | keine |
| **S3 Laufzeit** | `Permissions`-Katalog, `HasPermission`, Policy-Provider, Handler, `IPermissionChecker`, Cache, erweiterte `OnTokenValidated`-Abfrage. Die Rolle im Token wird nicht mehr verglichen. Claims `role` **und** Permissions nebeneinander. | keine (alte Attribute laufen weiter) |
| **S4 Controller umstellen** | Je Bereich ein Commit: `[Authorize(Roles=…)]` ⟶ `[HasPermission(…)]`, Inline-Prüfungen ⟶ `IPermissionChecker`. Test „Rollenmatrix unverändert“ bleibt grün. | keine |
| **S5 Verwaltung** | `RolesController`, Rollenverwaltung im `UsersController` (`roleId`), Schutzregeln (ADR-P6), Audit-Einträge, Katalog-Endpunkt. | neues Feature |
| **S6 Frontend** | `can()`, Umstellung der Rollenprüfungen, Seite „Rollen & Rechte“, Rollen-Auswahl im Benutzerdialog. | neues Feature |
| **S7 Release-Hinweise** | Changelog: Rollen sind jetzt einstellbar; bestehende Benutzer unverändert; Hinweis für API-Clients (Feld `role` deprecated). | – |
| **S8 Contract (frühestens zwei Releases später)** | Spalte `Users.role` und Enum `UserRole` entfernen, Token-Claim `role` entfernen, `role`-Feld der API entfernen. | Breaking nur für API-Clients, die das Feld nutzen |

**Kompatibilitätszusagen**

* Passwort-Hash, 2FA, Recovery-Codes, Geräte-Cookie und Cookie `uv_auth` bleiben unverändert.
* Bestehende Tokens bleiben gültig, auch mit dem alten `role`-Claim. Sie werden nicht mehr gegen die Datenbank verglichen, sondern die aktuellen Rechte kommen aus der Datenbank.
* API-Verträge: `role` in `UserResult` und `AuthSessionApiResult` bleibt bis S8 erhalten (Wert: Systemschlüssel bei Systemrollen, sonst Rollenname). `roleId` kommt hinzu.
  Für benutzerdefinierte Rollen ist `role` keine gültige Enum mehr: Das Frontend wertet bis zur Umstellung (S6) `permissions` aus, nicht `role`.
* Wer nach dem Update nichts einstellt, hat exakt das bisherige Verhalten (B3).

**Rückfall.** Bis S8 bleibt die Altspalte `role` erhalten und wird bei jeder Zuweisung einer Systemrolle mit gepflegt (benutzerdefinierte Rollen schreiben `USER`). Ein Revert von S3 bis S6 stellt den Altzustand ohne Datenverlust her.

---

## 10. Tests und Abnahme

* **Rollenmatrix als Charakterisierungstest (S0):** Für jeden Endpunkt und jede der drei Altrollen das erwartete Ergebnis (200/403). Läuft vor **und** nach S4 unverändert.
* **Katalogtests (Architektur):** Jeder Endpunkt hat `[Authorize]`, `[HasPermission]` oder `[AllowAnonymous]` (aus Endpunkt-Metadaten, wie in F6 S6 geplant); jedes Recht im Katalog wird von mindestens einem Endpunkt oder einer Inline-Prüfung verwendet; kein `Roles=` mehr nach S4.
* **Isolationstests:** Rolle, Rechte und Zuweisung fremder Mandanten ⟶ 404 bzw. FK-Fehler; zwei Mandanten mit gleichnamiger Rolle; Rollen-Seeding je Mandant.
* **Schutzregeln (ADR-P6):** Aussperrung, Teilmengenregel, eigene Rolle, Systemrolle löschen, Rolle mit Benutzern löschen.
* **Sofortwirkung:** Rollenänderung ⟶ nächste Anfrage mit alter Sitzung hat neue Rechte, ohne Neuanmeldung.
* **Capability:** Recht in Rolle, Capability aus ⟶ 403.
* **Migrationstest:** Kopie realistischer Daten (mehrere Benutzer je Rolle, gelöschte Benutzer, Mandant mit nur einem Admin), Ergebnis: jeder Benutzer hat die erwarteten Rechte.
* **Token-Altbestand:** Token mit altem `role`-Claim bleibt gültig; Token mit unbekanntem Benutzer wird abgelehnt.

---

## 11. Risiken

| Risiko | Gegenmaßnahme |
|---|---|
| Zu feiner oder zu grober Katalog | Katalog in S0 festlegen und mit der Rollenmatrix testen; Gruppierung in der Oberfläche; Erweiterung später nur additiv (neue Rechte sind für benutzerdefinierte Rollen standardmäßig aus). |
| Verhaltensänderung bei der Umstellung | Rollenmatrix-Test vor und nach S4; Systemrollen bilden den Ist-Zustand ab, inklusive der „großzügigen“ Rechte von `USER`. |
| Rechte vergessen, Endpunkt ungeschützt | Architekturtest über alle Endpunkte (kein Endpunkt ohne Schutzmarkierung). |
| Aussperrung durch falsche Einstellung | ADR-P6 Punkt 2 und 3; `ADMIN` wird zur Laufzeit als „alle Rechte“ aufgelöst. |
| Rechteausweitung über Rollenbearbeitung | Teilmengenregel (ADR-P6 Punkt 1) mit Test. |
| Stale Rechte durch Cache | Rollenversion im Schlüssel, bei jeder Anfrage aus der Datenbank gelesen (ADR-P3). |
| Mandanten-Ausbruch über Rollen-IDs | Zusammengesetzter FK, Filter, Analyzer gegen `FindAsync`, Isolationstests. |
| Datensatzbezogene Sichtbarkeit wird mit Rechten verwechselt | Dokumentierte Abgrenzung (Nicht-Ziele); Kalender-Sichtbarkeit je Termin bleibt in `CalendarService`. |
| Umfang Frontend | Schrittweise Umstellung hinter `can()`; alte Rollenfelder bleiben bis S8 lesbar. |

---

## 12. Offene Entscheidungen und Grenzen der Analyse

**Offene Entscheidungen**

1. **E1** Soll `USER` standardmäßig weniger dürfen als heute (z. B. Mails an alle, Mitglieder löschen)? Empfehlung: nicht in diesem Ticket ändern, sondern nach der Migration bewusst einstellen.
2. **E2** Ein Recht `members.purge` getrennt von `members.delete` (heute entscheidet die Rolle `ADMIN` über endgültig vs. weich)? Empfehlung: ja.
3. **E3** Mehrfachrollen sofort oder später? Empfehlung: später, wenn ein konkreter Fall auftritt (ADR-P4).
4. **E4** Namen der Systemrollen im Frontend (deutsch „Administrator“, „Kassenwart“, „Mitglied/Benutzer“) und ob sie umbenennbar sind. Empfehlung: umbenennbar, `system_key` bleibt.
5. **E5** Reihenfolge gegenüber F3: Empfehlung wie in Kapitel 8; Entscheidung vor Start von F3.
6. **E6** Katalog-Schnitt bei Belegen und Kalender (siehe 5.2, Hinweis) nach Inventar S0.

**Grenzen dieser Analyse.** Geprüft wurden alle Controller-Attribute (Auswertung per Skript), `Startup.cs` (JWT-Validierung), `UserEntity`, `UserRole`, die Mandanten-Klassen und die Inline-Prüfungen in
`ReceiptsController`, `MembersController` und `CalendarEventsController` (Kopfbereiche und Fundstellen). **Nicht** vollständig geprüft: Inline-Prüfungen in `ContributionsController`, `IncomeController` und
`CalendarFeedController` im Detail, `IbanMasking`, Services, die intern auf die Rolle schauen, die Frontend-Dateien Zeile für Zeile, `DemoDataService`. S0 schließt diese Lücke systematisch.
