# Multi-Tenant-Umbau: Stand und aktualisiertes Restkonzept

Stand: 2026-12-04 · Basis: `main` nach UV-71 bis UV-78 (Release 1.11.1) · Bezug: `konzept-multi-tenant-saas.md` (Revision 3/4, Stand 2026-10-29)

Dieses Dokument ersetzt das Hauptkonzept nicht. Es hält fest, **was vom Gesamtplan umgesetzt ist, was fehlt, was sich durch die
seitdem gelandeten Tickets geändert hat** und in welcher Reihenfolge der Rest sinnvoll angegangen wird. Alle Aussagen zum Ist-Zustand
stammen aus dem Code (Stichproben per `grep` und Dateilesen, siehe Abschnitt 6 für die Grenzen der Prüfung).

---

## 1. Kurzfassung

* **Erledigt ist der Kern von F4a** (Spalte `tenant_id`, Tabelle `Tenants`, Standardmandant, benannte Query-Filter `TENANT`/`SOFT_DELETE`,
  Stempeln neuer Zeilen, Hintergrunddienste je Mandant, Mandanten-Claim im Token, erste Isolationstests) und F0 S4 (EF Core 10).
* **Ungefähr 25 bis 30 % des Kerns** (F0 bis F6) sind fertig. Von der Cloud-Seite (F7 bis F18) existiert nichts.
* **Größte offene Blöcke im Kern:** ASP.NET Core Identity (F3, nicht begonnen), Rest von F4b (Wächter, `Find`-Bereinigung, feste GUIDs,
  Mandantenerkennung für öffentliche Endpunkte), Edition/Capabilities (F1), Infrastruktur-Abstraktionen (F2), Kernbibliothek/NuGet (F5)
  und Row Level Security samt Contract-Tests (F6).
* **Sicherheitsrelevante Lücken schon im heutigen Stand** (heute folgenlos, weil es nur einen Mandanten gibt, aber **vor dem ersten
  zweiten Mandanten zu schließen**): 38 `FindAsync`-Aufrufe umgehen den Mandantenfilter, kein Schreibwächter gegen fremde `tenant_id`,
  keine mandantenführenden Unique-Indizes für Benutzer, feste GUIDs kollidieren beim zweiten Mandanten, `DemoDataService` leert per
  `TRUNCATE ... CASCADE` alle Tabellen.
* **Empfehlung für den nächsten Schritt:** ein kleines Ticket „F4b-A Härtung“ (Wächter, `Find`-Verbot mit Analyzer, feste GUIDs weg),
  danach F3 (Identity) wie im Hauptkonzept vorgesehen.

---

## 2. Was seit dem Hauptkonzept passiert ist (Auswirkungen auf den Plan)

| Ticket | Inhalt | Wirkung auf den Plan |
|---|---|---|
| UV-71 | Vorbereitung Mandantenfähigkeit: `Tenants`, `tenant_id` überall außer Firmware, Filter, Stempel, Dienste je Mandant, Claim `tenant_id`, EF 10 | Erledigt F4 S1 (teilweise), S2, S3 (teilweise), S4 (teilweise), S6, S7 (teilweise), F0 S4, Teile von F6 S1 und S6. Der `DbMigrator` ist **entfernt** (MariaDB-Weg in `legacy-update/`), damit entfällt F17 S4. |
| UV-72 | Erst-Einrichtung per Setup-Dialog statt Standard-Admin (`SETUP_TOKEN`, `POST /setup`) | Ersetzt F2 S5 (`IInitialAdminProvisioner`) für Standalone und macht „Startpasswort-Pflicht“ aus F3 S8 überflüssig. **Neu zu klären:** Setup ist heute an den Standardmandanten gebunden; für Managed braucht es einen Einladungsweg je Mandant (F8 S4). |
| UV-69 | Mail bei Anmeldung von neuem Gerät (`UserDevices`, Cookie `uv_device`) | Zusätzliche mandantenbezogene Tabelle mit eindeutigem Index `(tenant_id, user_id, token_hash)`. Beim Identity-Umbau (F3) mitnehmen, nicht doppelt bauen: `LoginNotificationQueue` trägt bereits `TenantId`. |
| UV-65, UV-70 | Einnahmen, Quittungen, EÜR-Export, Rolle Kassenwart für Pläne/Kategorien | Neue Nummernkreise (`PaymentAcknowledgements`) sind mandantenfähig angelegt. EÜR/Finanzanalyse sind teure Abfragen für F15 S3 (Lese-Replikat). |
| UV-74 | Rechtstext im Anmeldeformular, Einbettung per `embed.js`, erlaubte Domains (CSP `frame-ancestors`), neue Tabelle `EnrollFormSettings` (unique `tenant_id`) | Neue **öffentliche** Endpunkte (`/self-enrollment/embed-policy`, `/embed/enroll`, `embed.js`) brauchen die Mandantenerkennung aus F4 S10. Der nginx-Block `auth_request` muss im Managed-Proxy nachgebaut werden. Das Frontend kennt `PublicBaseUrl` an sechs Stellen im Backend (F6 S4). |
| UV-77 | Pro-Mandant-Advisory-Lock (PostgreSQL) beim Anlegen von Mitgliedern und bei der Selbstanmeldung | Gutes Muster für F6 S7 (Nebenläufigkeit). Hat aber keinen SQLite-Pfad, daher bei Isolationstests auf SQLite prüfen, dass der Code ohne Lock läuft. |
| Repo-Umzug | Quelle ist jetzt das Repository `club-management` (Commit „move from uni-verein“) | Das Hauptkonzept nennt `uni-verein` als offenes Repo, der Name des geschlossenen Repos und der NuGet-Präfix müssen **neu festgelegt** werden (E7, E21). |

---

## 3. Status je Feature (Soll laut Hauptkonzept gegen Ist im Code)

Legende: ✅ erledigt · 🟡 teilweise · ⬜ offen

### F0: Vorbereitung

| Stufe | Status | Befund |
|---|---|---|
| S1 Charakterisierungstests | 🟡 | Integrationstests vorhanden, Lücken (Rollenmatrix je Endpunkt, Backup-Roundtrip, Seeder-Ergebnis) nicht systematisch geschlossen. |
| S2 Inventar | ⬜ | Anhang 10.1 des Hauptkonzepts nicht aktualisiert. Teilergebnisse stehen in Abschnitt 4 unten. |
| S3 Hygiene | ⬜ | `ContributionService` ist in `Startup.cs` weiterhin doppelt registriert (Zeilen 75 und 79). `redme.md` heißt weiter so. |
| S4 EF Core 10 | ✅ | Mit UV-71. |
| S5 Architekturdokumente | 🟡 | Konzept liegt in `docs/`, ist aber **nicht eingecheckt** (untracked). Keine ADR-Einzeldateien, `CONTRIBUTING.md` ohne Open-Core-Abschnitt. |
| S6 Entscheidungen | ⬜ | Kapitel 9 ohne Entscheidungsdatum. |

### F1: Edition und Capabilities: ⬜ nicht begonnen
Nur `DemoMode.IsResetEnabled` (Konfigurationsschlüssel `Demo:Enabled`). Es gibt kein `IEditionInfo`, kein `IFeatureGate`, kein
`RequiresFeature`; Backup, Versionsprüfung und `FirmwareCheckBackgroundService` sind nicht abschaltbar. Frontend bekommt `demo`, aber keine `capabilities`.

### F2: Infrastruktur-Abstraktionen: ⬜ nicht begonnen
* `ReceiptService` und `ReceiptsController` greifen direkt auf `File.*` und `RECEIPT_STORAGE_PATH` zu, kein `IFileStorage`, `ReceiptFiles` ohne `size_bytes`/`sha256`/`storage_key`.
* `BackupService` ruft `pg_dump`/`psql` mit festem Host `-h db` auf.
* `CryptoService`, `JwtService`, `TwoFactorService` lesen Schlüssel direkt aus der Konfiguration.
* `MailService` ist kein `ISystemMailSender`; `DefaultDataSeeder` bleibt ein Block (Standardmandant, Plan, Kategorien, Admin-ID).
* `Database.Migrate()` läuft unbedingt beim Start.

### F3: ASP.NET Core Identity: ⬜ nicht begonnen
`UserEntity` ist weiterhin eine eigene Klasse (`Username`, `Email` …), kein `IdentityUser`. `session_version`, eigene Hash-Logik, eigene Lockout-Tracker
(`LoginAttemptTracker`, `AccountLockoutTracker`) und 2FA-Logik (UV-67) bestehen unverändert. Es gibt **keinen** Datenbank-Unique-Index auf Benutzername/E-Mail (nur Codeprüfung).
Dadurch ist die in Revision 4 begründete Reihenfolge („Benutzertabelle nur einmal anfassen“) weiter gültig: `tenant_id` ist da, Identity legt `(tenant_id, normalized_…)` direkt an.

### F4: Mandantenfähiges Schema

| Stufe | Status | Befund |
|---|---|---|
| S1 Verträge | 🟡 | Vorhanden: `ITenantProvider` (DAL), `TenantContext` (immer Standardmandant), `TenantScopedEntity` (Basisklasse statt Interface), `TenantEntity.DefaultId`. **Fehlen:** `ITenantResolver`, `ITenantEnumerator`, `ITenantScopeFactory` (als Schnittstellen; `ForEachTenantAsync` und `CreateTenantScope` sind Erweiterungsmethoden auf `IServiceScopeFactory`), `[GlobalEntity]`, `IRateLimitKeyProvider`, `ITenantConnectionInitializer`. Alles liegt in `UniVerein.Api` bzw. `UniVerein.DAL`, es gibt kein `UniVerein.Abstractions`. |
| S2 Klassifikation | 🟡 | Mandantenbezogen = erbt `TenantScopedEntity`; global = `FirmwareVersion*`. Test `EveryTenantScopedEntity_HasTheTenantFilter` prüft den Filter, aber **kein Test erzwingt, dass jede neue Entity klassifiziert wird** (Reflection-Test „Entity ohne Klassifikation ⇒ Build rot“ fehlt). Hinweis: `FirmwareVersionNotificationEntity` hängt an Benutzern, wurde aber als global belassen; das Hauptkonzept sah sie als mandantenbezogen vor. |
| S3 Schema | 🟡 | `tenant_id` mit Fremdschlüssel auf `Tenants` und Einzelindex auf jeder Tabelle. Unique-Indizes mit `tenant_id`: `BookingNumbers`, `PaymentAcknowledgements`, `UserDevices`, `EnrollFormSettings`. **Fehlen:** partielle Unique-Indizes für die Singleton-Tabellen `CreditorConfigs`, `WebPageConfigs`, `MailSettings`, `CalendarSettings`, `LinkSettings`; Unique `(tenant_id, …)` für Benutzername/E-Mail (kommt mit F3); führende Verbundindizes `(tenant_id, …)` für Mitglieder, Beiträge, Belege, Einnahmen, Audit-Log, Benachrichtigungen, Kalender; bestehende Indizes wie `(UserId, Type)` oder `(EventId, UserId)` sind nicht mandantenführend. Die Migration `AddTenantsAndUserDevices` hat den konstanten `DEFAULT` (Wiederherstellung per UV-71-Commit), er ist **noch nicht entfernt**. |
| S4 `AppDbContext` | 🟡 | Benannte Filter `TENANT` und `SOFT_DELETE` (Enum `QueryFilter`) ✅, Stempeln bei `Added` ✅ (inklusive synchronem `SaveChanges`). **Fehlt:** Wächter, der bei fremder oder **geänderter** `TenantId` wirft (heute stempelt der Kontext nur, wenn `TenantId == Guid.Empty`; eine absichtlich gesetzte fremde `TenantId` wird durchgereicht); Entfernen des `DEFAULT`s. |
| S5 Zugriffsstellen | 🟡 | 14 `IgnoreQueryFilters`-Aufrufe, **alle** über die Enum-Erweiterung (nur `SOFT_DELETE`) ✅. **Offen:** 38 `FindAsync`/`Find`-Aufrufe in 18 Dateien (Controller `Members`, `CalendarEvents`, `Users`, `Receipts`, …, Services `MemberService`, `PendingSelfEnrollmentService`), die den Mandantenfilter umgehen. Kein `BannedApiAnalyzers`/`BannedSymbols.txt`. Raw SQL nur noch in `DemoDataService` (`TRUNCATE … CASCADE`, `DELETE FROM`), das wirkt auf **alle** Mandanten. Kein Test „fremde GUID über jeden Endpunkt ⇒ 404“. |
| S6 Hintergrunddienste | ✅ | `ForEachTenantAsync` mit eigenem Scope je Mandant; Fehler eines Mandanten blockieren andere nicht (Test vorhanden). Parallelitätslimit fehlt (heute sequenziell, für den Start ausreichend). `DemoResetBackgroundService` und `FirmwareCheckBackgroundService` laufen weiter ohne Capability. |
| S7 In-Memory | 🟡 | `LoginAttemptTracker` nutzt den Schlüssel `"{tenantId}|{username}"` ✅, `AccountLockoutTracker` ist nach Benutzer-GUID getrennt (reicht). `CalendarMailJob` und `LoginNotificationJob` tragen `TenantId` ✅. **Offen:** Limits „30 Jobs je Akteur und Stunde“ je Mandant prüfen, austauschbarer Speicher (`ILoginAttemptStore`) für mehrere Instanzen (F15). |
| S8 SignalR/Logging/Rate-Limit | ⬜ | `EmailProgressHub`/`MailService` senden über `Clients.Client(connectionId)` ohne Mandantenbindung. Kein Serilog-Enricher `TenantId`, kein `IRateLimitKeyProvider`, kein Argon2-Parallelitätslimit. |
| S9 Seeds/feste GUIDs | ⬜ | `Program.cs` enthält weiter `AdminUserId`, `ContributionPlanDefaultId` und die fünf `MemberCategories*`-IDs. Genutzt in `MembersController` (2×), `MailController` (2×), `ImportController` (2×), `DefaultDataSeeder`, `DemoDataService`. `ContributionPlanEntity` hat kein Kennzeichen `IsDefault`. Der Seeder legt Plan/Kategorien nur für den Standardmandanten an. |
| S10 Öffentliche Endpunkte | ⬜ | Der Mandant ist immer der Standardmandant; es gibt keinen `ITenantResolver`, keine Middleware, kein 404 ohne Mandant. Betrifft Selbstanmeldung, Embed (UV-74), öffentlichen Kalender, Kalender-Feed (Token noch nicht an den Mandanten gebunden), `web-page-config`, Login. |
| S11 Belege | ⬜ | `ReceiptFiles` hat `tenant_id`, aber Dateien liegen flach unter `RECEIPT_STORAGE_PATH/<GUID>`; `IFileStorage` fehlt. |

### F5: Kernbibliothek, NuGet: ⬜ nicht begonnen
Es gibt `UniVerein.Api`, `UniVerein.DAL`, `UniVerein.IntegrationTests`, **kein** `UniVerein.Abstractions`/`Core`/`Testing`. Controller und Services sind `public`
und haben `Program.*`-Abhängigkeiten (feste GUIDs, siehe F4 S9). Keine `AddUniVereinCore`-Eintrittspunkte, keine Paketierung.

### F6: Mehrmandanten-Sicherheit

| Stufe | Status | Befund |
|---|---|---|
| S1 Tenant-Claim | 🟡 | Claim heißt `tenant_id` (Konzept: `tid`, Name egal, **Entscheidung nötig**). `OnTokenValidated` vergleicht mit `CurrentTenantId` ✅. **Abweichung vom Plan:** Tokens **ohne** Claim bleiben gültig (Rückwärtskompatibilität, UV-71). Sobald es einen zweiten Mandanten gibt, muss das enden (siehe Abschnitt 5, Punkt 7). |
| S2 bis S4 | ⬜ | Keine mandantenbezogenen Schlüssel/Audience, keine Cookie-Prüfung, `PublicBaseUrl` weiter frei einstellbar. |
| S5 RLS | ⬜ | Kein `TenantRlsConnectionInterceptor`, kein Skriptgenerator. |
| S6 Isolationstests | 🟡 | `TenantIsolationTests` mit 9 Tests (SQLite, zwei Mandanten): Filter vollständig, Stempeln, Abfragen, Soft-Delete-Filter, Buchungsnummern, `ForEachTenantAsync`, Token, Benutzer. **Fehlt:** Test über **alle** Endpunkte (aus Endpoint-Metadaten), fremde ID in Pfad/Body, Audit-Log/Hub/Belege getrennt, PostgreSQL-Variante, Architekturtests, wiederverwendbare Basis (`UniVerein.Testing`). |
| S7 bis S9 | ⬜ | Nebenläufigkeit zweier Mandanten, zusammengesetzte Fremdschlüssel, Pen-Test-Liste. |

### F7 bis F18: ⬜ vollständig offen
Kein geschlossenes Repo, kein Katalog (`platform`-Schema), keine Rollen/RLS-Bootstrap, kein Provisioning, keine Plattform-Identität, kein Mandanten-Paket,
keine Schlüsselverwaltung je Mandant, keine Konsole, keine Pläne/Abrechnung, kein Betriebskonzept, keine Rechtstexte, kein Bestandsdaten-Import.
Einzig vorhanden und relevant: CI (`ci.yml`), Dependabot/Trivy, Mail/Setup-Mechanismen aus UV-72.

---

## 4. Teilergebnisse des Inventars (F0 S2), Stand heute

| Thema | Zahl/Befund |
|---|---|
| `Find`/`FindAsync` | 38 Aufrufe in 18 Dateien (Rangfolge: `MembersController` 7, `CalendarEventsController` 5, übrige je 1–2) |
| `IgnoreQueryFilters` | 14, alle mit Enum (nur `SOFT_DELETE`), keiner ohne Namen |
| Raw SQL | nur `DemoDataService` (vier Stellen) |
| Feste GUIDs | 7 Konstanten in `Program.cs`, 9 Verwendungsstellen außerhalb |
| Datei-/Prozesszugriffe | `ReceiptService`, `ReceiptsController` (Export), `BackupService` (`pg_dump`, `psql`, `/tmp`), `DemoDataService` |
| Singleton-Tabellen ohne Unique-Index je Mandant | `CreditorConfigs`, `WebPageConfigs`, `MailSettings`, `CalendarSettings`, `LinkSettings` |
| Statischer Zustand | `LoginAttemptTracker`, `AccountLockoutTracker`, `CalendarMailQueue`, `LoginNotificationQueue` (Singletons, mandantenfähig angelegt), `EnrollLegalText.Cache` (Schlüssel = Inhalt, unkritisch) |
| Doppelregistrierung | `ContributionService` (`Startup.cs` Z. 75 und 79) |

---

## 5. Was konkret fehlt: geordnete Restliste

Die Reihenfolge folgt Revision 4 des Hauptkonzepts, **angepasst an den Ist-Stand** (F4a ist weitgehend fertig, F3 steht als Nächstes).
Jedes Ticket ist ein Branch mit mehreren `UV-x:`-Commits ohne Stufen-PRs, neue C#-Typen je Datei, Klassen statt Records.

```
[fertig] F0 S4, F4a (Rest: S3 Indizes, S2-Test)
   │
   ▼
F4b-A Härtung ──► F3 Identity (S1–S7) ──► F1 ──► F2 ──► F3 S8 ──► F4b-B ──► F5 ──► F6 ──► F7 …
(Wächter, Find,                                                  (Resolver, Hub,
 GUIDs, Index)                                                    öffentliche Endpunkte)
```

### Schritt 1: F4b-A Härtung (neu geschnitten, ca. 1,5 bis 2 Wochen)
Unabhängig von Identity, senkt sofort das Isolationsrisiko und räumt `Program.*`-Abhängigkeiten ab (Voraussetzung für F5).

1. **Wächter** in `SaveChangesAsync`/`SaveChanges`: wirft, wenn eine `Added`-Zeile eine fremde `TenantId` trägt oder eine `Modified`-Zeile ihre `TenantId` ändert. Danach den `DEFAULT` aus der Migration entfernen (Expand/Contract: eigene Migration).
2. **`Find`/`FindAsync` ersetzen** durch `FirstOrDefaultAsync(x => x.Id == id)` an allen 38 Stellen; `BannedApiAnalyzers` mit `BannedSymbols.txt` (verbietet `Find`, `FindAsync`, `IgnoreQueryFilters()` ohne Namen, `ExecuteSqlRaw*` außer Allowlist). Test „GUID eines anderen Mandanten ⇒ 404“ pro Controller.
3. **Feste GUIDs entfernen** (F4 S9): „Alle“-Kategorie über `Category == "ALL"`, Standardplan über neue Spalte `IsDefault` am Beitragsplan (Backfill), „Student“ über Schlüssel, Admin über Rolle/Benutzername statt `AdminUserId`. `DemoDataService` und `frontend/e2e/BackendClient.ts` mitziehen. `DefaultDataSeeder` in `IReferenceDataSeeder` (je Mandant, neue GUIDs) und Standardmandant-Anlage trennen.
4. **Index-Nachzug** (F4 S3): partielle Unique-Indizes `(tenant_id) WHERE deleted_at IS NULL` für die fünf Singleton-Tabellen (Duplikatprüfung vorab, klare Fehlermeldung); führende Verbundindizes `(tenant_id, …)` für die häufigen Abfragen; PostgreSQL und SQLite getrennt prüfen.
5. **Klassifikationstest** (F4 S2): Reflection-Test „jede Entity ist `TenantScopedEntity` oder trägt `[GlobalEntity]`“, Entscheidung für `FirmwareVersionNotificationEntity` (global lassen oder mandantenbezogen machen).
6. **`DemoDataService` absichern:** `TRUNCATE … CASCADE` und `DELETE FROM` laufen nur, wenn die Edition `Demo` ist und genau ein Mandant existiert; sonst Abbruch.
7. **Hygiene** (F0 S3): doppelte `ContributionService`-Registrierung, `redme.md` umbenennen, Konzeptdatei und ADR-Gerüst einchecken.

### Schritt 2: F3 Identity (S1 bis S7, 4 bis 5 Wochen)
Unverändert wie im Hauptkonzept, mit diesen **Anpassungen**:
* Unique-Indizes direkt als `(tenant_id, normalized_user_name)` und `(tenant_id, normalized_email)`.
* S8 „Startpasswort-Pflicht“ entfällt (UV-72), **Einladung und Passwort-Reset** bleiben. Der Setup-Dialog bleibt Standalone-Einstieg.
* 2FA (UV-67), Gerätemail (UV-69) und `session_version` werden in die Identity-Stores (S4, S6) überführt; die Antwortformate des Logins bleiben **unverändert**.
* **Alt-Tokens:** Einmaliger Sitzungsverlust wird eingeplant (Changelog-Hinweis), zugleich wird der Claim `tenant_id` Pflicht (Ende der Übergangsregel aus UV-71).

### Schritt 3: F1 bis F2 (ca. 3 Wochen)
Wie Hauptkonzept. Ergänzungen: Edition `Demo` aus `DemoMode` herleiten (S2), `GET /web-page-config` liefert `capabilities`, Backup/Update-Hinweis/Firmware per Capability (S4 bis S6). F2 S5 reduziert sich (nur `IReferenceDataSeeder`, der Initial-Admin-Teil ist durch UV-72 erledigt, dort nur auf `ITenantContext` umstellen).

### Schritt 4: F4b-B (ca. 1,5 Wochen)
`ITenantResolver` und Middleware, **Standalone: immer Standardmandant**; Managed: Host ⇒ Mandant. Öffentliche Endpunkte (Selbstanmeldung, Embed/`embed.js`, öffentlicher Kalender, Kalender-Feed mit an den Mandanten gebundenem Token, `web-page-config`, Login) arbeiten nur im aufgelösten Mandanten, sonst 404.
`EmailProgressHub` mit Mandantenbindung, Serilog-Enricher `TenantId`, `IRateLimitKeyProvider`, Argon2-Parallelitätslimit, Beleg-Adressierung `(TenantId, FileId)` über `IFileStorage` (F4 S11).
`PublicBaseUrl` im Managed-Betrieb **nicht frei einstellbar** (aus Host abgeleitet), betrifft UV-74 (Einbettung, erlaubte Domains) und E-Mail-Links.

### Schritt 5: F5 und F6 (ca. 6 bis 7 Wochen)
Wie Hauptkonzept. Zusätze aus dem Ist-Stand:
* Vor dem Verschieben (F5 S1) muss F4b-A fertig sein (keine `Program.*`-Verwendung im Kern).
* F6 S6 baut auf den vorhandenen neun Tests auf und ergänzt Endpunkt-Generierung, PostgreSQL-/RLS-Variante und die abstrakte Basis `TenantIsolationContractTests` in `UniVerein.Testing`.
* F6 S7: Der Advisory-Lock aus UV-77 wird zum Muster für Buchungs-/Quittungsnummern; SQLite-Pfad ohne Lock testen.
* F6 S1: Claim-Name und Token-Pflicht festlegen (Entscheidung E24 unten).

### Schritt 6: Cloud (F7 bis F18)
Unverändert. Bleibt der Reihenfolge nach: F7 ⇒ F8 ⇒ F9 ⇒ F10 ⇒ F11 ⇒ F12 ⇒ F13 ⇒ F14 ⇒ F15 ⇒ F17 ⇒ F18, F16 parallel. Die einzige Änderung: **F17 S4 entfällt** (DbMigrator entfernt); F17 S1 muss zusätzlich Setup-Token, Gerätetabelle, `EnrollFormSettings`, Einnahme-/Quittungsnummern und die neuen UV-65-Tabellen im Mandanten-Paket abdecken.

---

## 6. Geänderte und neue offene Entscheidungen

| # | Frage | Empfehlung | Bis wann |
|---|---|---|---|
| E7/E21 | Repo-Name, NuGet-Präfix und Feed nach dem Umzug nach `club-management` | Jetzt festlegen, sonst blockiert F5 S6 | vor F5 |
| E24 | Claim-Name `tenant_id` (heute) oder `tid`? Pflicht-Claim ab wann? | `tenant_id` beibehalten (bereits ausgerollt), Pflicht mit dem Identity-Release (F3) | vor F3 S6 |
| E25 | `FirmwareVersionNotificationEntity`: global lassen oder mandantenbezogen? | Mandantenbezogen (hängt an Benutzern), Firmware-Version selbst bleibt global und ist nur in Standalone aktiv | vor F4b-A |
| E26 | Einladungsweg für den Erstadmin je Mandant (ersetzt `POST /setup` im Managed-Betrieb) | Identity-Einladungstoken über `ISystemMailSender`, Setup-Endpunkt in Managed nicht gemappt | vor F8 S4 |
| E27 | Wie funktioniert `auth_request`/Embed-Policy (UV-74) hinter dem Managed-Proxy? | Mandantenerkennung im Proxy über Host, Policy je Mandant aus `EnrollFormSettings` | vor F4b-B |
| E16, E17, E18 | Beleg-Speicher, RLS-Pflicht, zusammengesetzte Fremdschlüssel | wie Hauptkonzept (O2 oder O3, RLS ja, Verbund-FK für die Hauptbeziehungen) | vor F2 S1 bzw. F6 |

---

## 7. Aufwand (Restschätzung)

Eine erfahrene Person in Vollzeit-Wochen, **Unsicherheit ±40 %**, Zahlen aus dem Hauptkonzept um den bereits gelandeten Anteil reduziert.

| Feature | Hauptkonzept | Rest |
|---|---|---|
| F0 | 1,5 | 0,5 (Inventar, Tests, Hygiene) |
| F4 (a+b) | 5 bis 6 | ca. 3 (S3-Nachzug, S4/S5 Wächter/Find, S8 bis S11) |
| F3 | 4 bis 5 | 4 bis 5 (minus 0,5 für S8) |
| F1 | 1 | 1 |
| F2 | 2 | 1,5 bis 2 |
| F5 | 3 bis 4 | 3 bis 4 |
| F6 | 3 | 2,5 |
| **Summe Kern** | 20 bis 24 | **ca. 15 bis 19** |
| Summe Cloud (F7 bis F18) | 29 bis 33 | 29 bis 33 (F17 −0,3) |

**Kürzester Weg zum ersten zahlenden Kunden (Silo):** F4b-A ⇒ F3 ⇒ F1 ⇒ F2 (ca. 9 bis 11 Wochen), parallel F4b-B, F5, F6.
**Echter Mehrmandanten-Pilot:** Kern komplett (≈ 15 bis 19) plus F7 bis F11 und minimale F13 (≈ 28 bis 34 Wochen).

---

## 8. Grenzen dieser Prüfung

Gelesen wurden `AppDbContext`, Tenancy-Dateien, `Startup.cs`, `Program.cs`, `JwtService`, die Hintergrunddienste (Aufrufstellen), `ReceiptService`,
`BackupService`, `ReferenceDataService`, der Changelog bis 1.10.0 sowie die Namens- und Anzahlprüfung per `grep`. **Nicht** geprüft: jeder Controller im Detail
(ob die 38 `FindAsync`-Stellen alle auf mandantenbezogenen Entities arbeiten), Frontend-Seiten, `docker-compose*`-Dateien, `ci.yml`, Inhalte der Migrationsdateien Zeile für Zeile
und der Zustand der Tests (nicht ausgeführt). Die Prozentangabe in der Kurzfassung ist eine Schätzung aus dem Verhältnis erledigter zu offener Stufen.
