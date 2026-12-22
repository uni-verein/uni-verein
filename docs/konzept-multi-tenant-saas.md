# Konzept: Standalone und Multi-Tenant-SaaS (Open Core)

Status: Entwurf zur Diskussion · Stand: 2026-10-29 · Basis: Branch `UV-65-Income-overview` (nach `UV-70`)

**Revision 2:** Vorgabe des Auftraggebers: **alle Mandanten teilen sich eine einzige Datenbank** (ein Schema, Spalte `tenant_id`). Außerdem werden die **Belege** (Dateien) als eigenes Architekturthema behandelt (ADR-10, F11). Die erste Fassung hatte „Datenbank pro Mandant“ empfohlen; das ist verworfen, die betroffenen Kapitel (ADR-2, F4 bis F8, F10 bis F12, F15, F17, Risiken, Aufwand) sind neu geschrieben.

**Revision 3:** Paketmodell geschärft (ADR-11): Der Backend-Kern wird als **NuGet-Pakete** veröffentlicht; die Tenant-Version ist ein dünner Host, der den Kern einbindet und über ein Cloud-Paket **zusätzliche APIs** bereitstellt; die Plattform-Verwaltung ist ein **eigener Host mit eigener Verwaltungs-App**.

> Dieses Dokument ändert keinen Code. Es beschreibt Zielbild, Architekturentscheidungen und einen Migrationspfad in
> aufeinander aufbauenden Features. Alle Aussagen zum Ist-Zustand stammen aus dem Code (Dateipfade sind angegeben).
> Was ich **nicht** vollständig geprüft habe, ist in Kapitel 1.7 aufgelistet.

---

## Inhaltsverzeichnis

0. Kurzfassung
1. Ausgangslage (Ist-Analyse)
2. Zielbild und Anforderungen
3. Architekturentscheidungen (ADR)
4. Zielarchitektur
5. Migrationspfad: Features F0 bis F18
6. Querschnittsthemen (Tests, CI/CD, Releases, Konventionen)
7. Risiken und Gegenmaßnahmen
8. Aufwandsschätzung und Reihenfolge
9. Offene Entscheidungen
10. Anhang (Inventare, Checklisten, Glossar)

---

## 0. Kurzfassung

**Ziel.** Die Software bleibt wie bisher als eigenständige Installation (Docker Compose, ein Verein, eine Datenbank)
betreibbar. Zusätzlich kann ein **nicht quelloffener Teil** („Cloud“) denselben Kern als Mehrmandanten-Dienst (SaaS)
betreiben, bei dem **alle Mandanten in einer einzigen Datenbank** liegen. Im Managed-Modus gibt es für Vereins-Admins keine
Backup- und Restore-Pfade mehr; Backups, Wiederherstellung und Mandantenverwaltung gehören ausschließlich dem
Plattform-Superuser. Die Benutzerverwaltung läuft überall über **ASP.NET Core Identity**. Belege (Quittungen, Rechnungen als
Dateien) bleiben ein erstklassiges Thema: isoliert, konsistent gesichert, revisionsfähig.

**Kernentscheidungen (Empfehlung, Begründung in Kapitel 3):**

| # | Entscheidung | Kurz |
|---|---|---|
| 1 | Abhängigkeitsrichtung | Das **geschlossene Repo referenziert den offenen Kern**, nie umgekehrt. Der Kern kennt „Cloud“ nur als Erweiterungspunkte (Interfaces). |
| 2 | Mandantentrennung | **Eine gemeinsame Datenbank, ein Schema, `tenant_id` in jeder mandantenbezogenen Tabelle.** Schutz in sechs Schichten: Entity-Markierung, EF-Filter, Schreibwächter in `SaveChanges`, mandantenführende Indizes, **PostgreSQL Row Level Security** (nur Managed) und automatisierte Isolationstests. |
| 3 | Betriebsmodus | Kein `#if`, sondern eine **Edition** (`Standalone` / `Managed`) plus **Capabilities** (Feature-Gates). Verallgemeinert den vorhandenen Demo-Modus. |
| 4 | Identity | `UserEntity` wird zu einem ASP.NET-Core-Identity-User (`IdentityUserContext`), Benutzername und E-Mail sind **je Mandant** eindeutig. Argon2id-Hashes, TOTP und Recovery-Codes bleiben kompatibel. **Plattform-Superuser sind eine zweite, getrennte Identity** im geschlossenen Teil. |
| 5 | Backup | Im Core nur noch ein austauschbarer `IBackupProvider`. Im Managed-Modus sind die Endpunkte **nicht gemappt**, und das Image enthält keine Postgres-Client-Tools. Die Plattform sichert den gesamten Cluster (PITR) und kann einzelne Mandanten über ein **Mandanten-Paket** exportieren, wiederherstellen, verschieben und löschen. |
| 6 | Belege | Zugriff nur über `IFileStorage` (Metadaten mit Größe und SHA-256 in der DB). Standalone: Dateisystem wie heute. Managed: **Objektspeicher mit Mandantenpräfix** oder wahlweise **in der Datenbank** (`DbFileStorage`). Verzögertes physisches Löschen, damit Datenbank-Wiederherstellung und Dateien konsistent bleiben (ADR-10). |
| 7 | Verschlüsselung | `CRYPTO_KEY`/`HMAC_KEY`/`Jwt:Key` hinter einem `IKeyProvider`. Managed: Schlüssel je Mandant (Envelope Encryption), dadurch Crypto-Shredding beim Löschen. |
| 8 | Verteilung | Der Kern wird von Anfang an als **NuGet-Pakete mit SemVer** veröffentlicht (`UniVerein.Abstractions`, `.DAL`, `.Core`, `.Testing`). Die Cloud-Pakete (`UniVerein.Cloud.*`) liegen auf einem privaten Feed (ADR-11). |
| 9 | Hosts und Verwaltung | Drei dünne Hosts: Standalone (offen), **TenantHost** (Kern + Cloud-Zusatz-APIs) und **PlatformHost** (Plattform-API, Worker). Die Verwaltung ist eine **eigene SPA** gegen den PlatformHost; Zugangsdaten mit Rechten über alle Mandanten liegen nie im TenantHost. |

**Was die gemeinsame Datenbank im Code bedeutet** (konkret gefunden, Details in 1.4 und F4):

* ca. 30 Entities brauchen `tenant_id`; fast alle Unique-Indizes (Buchungsnummern, Quittungsnummern, Benutzernamen) müssen ihn aufnehmen.
* **`FindAsync(id)` ignoriert globale Query Filter** und wird in Controllern verwendet. Jede dieser Stellen ist sonst ein Mandanten-IDOR und muss ersetzt (und per Analyzer verboten) werden.
* 13 Stellen mit `IgnoreQueryFilters()` würden den Mandantenfilter mit abschalten. EF Core 10 hat **benannte Filter**, deshalb ist das EF-10-Upgrade (F0) jetzt zwingend.
* Die **festen GUIDs** (`AdminUserId`, Standard-Beitragsplan, fünf Mitgliedskategorien) sind Primärschlüssel und würden zwischen Mandanten kollidieren. Sie werden durch Schlüssel-Lookups ersetzt (`MemberCategoryEntity.Category` existiert bereits). Das Frontend nutzt diese GUIDs nicht (nur `frontend/e2e/BackendClient.ts`).
* Einzelmandanten-Wiederherstellung und -Löschung gibt es in einer gemeinsamen Datenbank nicht mehr geschenkt. Dafür entsteht ein **Mandanten-Paket-Werkzeug** (Export/Import je `tenant_id`), das zugleich Datenportabilität, Onboarding aus Standalone und Mandanten-Verschiebung abdeckt (F10, F17).
* Ein Datenbankausfall trifft alle Mandanten gleichzeitig (Blast Radius). Deshalb gehören Hochverfügbarkeit, PITR und eine Ausweichoption „zweite Datenbank (Shard)“ in die Planung (F15).

**Reihenfolge.** Zuerst Dinge, die auch Standalone-Nutzern nützen und das Risiko senken (F1 Edition/Feature-Gates, F2
Abstraktionen inkl. Belege, F3 Identity). Danach das mandantenfähige Schema im Kern (F4 bis F6), erst dann das geschlossene
Repo (F7 bis F15). Compliance (F16) läuft parallel, Rollout (F17, F18) zum Schluss.

**Grober Aufwand (Einzelentwickler in Vollzeit-Wochen, Unsicherheit ±40 %):** Kern-Umbau F0 bis F6 ≈ 20 bis 24 Wochen
(F4 ist mit der gemeinsamen Datenbank der größte Block), geschlossener Teil bis zum zahlungsfähigen Pilotbetrieb (F7 bis F14) ≈ 22 Wochen,
Betrieb, Skalierung und Rollout (F15 bis F18) danach weitere ≈ 9 Wochen (Details in Kapitel 8). Ein Zwischenschritt „Silo-Betrieb“ (eine Instanz pro Kunde, ADR-2
Variante A) liefert nach F1 bis F3 plus einem kleinen Provisioning-Skript bereits erste zahlende Kunden.

---

## 1. Ausgangslage (Ist-Analyse)

### 1.1 Projektstruktur

```
backend/
  UniVerein.Api/             ASP.NET Core 10, Controller + Services + Hosted Services (Executable)
  UniVerein.DAL/             EF Core 9.0.21 + Npgsql 9.0.4 (+ SQLite), Entities, Migrations
  UniVerein.DbMigrator/      Einmalwerkzeug MariaDB -> PostgreSQL (Altlast, Version 1.3.1 -> 1.4.0)
  UniVerein.IntegrationTests/  68 Testdateien, WebApplicationFactory, SQLite-Variante des Backups
frontend/                    React + Vite + PWA, ruft immer `/api` (gleicher Origin) auf
docker-compose-*.yml, nginx.conf, Caddyfile    Deployment (prod, prod-image, tls, demo, update)
LICENSE                      Apache License 2.0
```

Auffällig: `Program.cs` + `Startup.cs` sind noch klassisch getrennt, die gesamte Anwendungslogik liegt in
`UniVerein.Api` (Controller und Services in einem Projekt). Es gibt **keine** Bibliothek, die ein anderes Host-Projekt
einbinden könnte. Das ist der erste strukturelle Engpass für Open Core (siehe F5).

### 1.2 Authentifizierung und Benutzer heute

| Aspekt | Ist | Fundstelle |
|---|---|---|
| Benutzermodell | `UserEntity : BaseEntity`, Tabelle `Users`, Felder `Username`, `Email` (verschlüsselt, optional), `PasswordHash`, `Role` (Enum als String), `FailedAttempts`, `BlockingLoginTimeout`, `LastFailedLoginAttempt`, `TotpSecret` (verschlüsselt), `TotpEnabled`, `TotpLastUsedStep`, `SessionVersion` | `UniVerein.DAL/Entities/UserEntity.cs` |
| Rollen | Genau eine Rolle pro Benutzer: `ADMIN`, `USER`, `FINANCIAL_MANAGER`; Controller nutzen `[Authorize(Roles = nameof(UserRole.ADMIN))]` | `Enums/UserRole.cs`, Controller |
| Passwort-Hash | Eigenes Format: Base64(Salt 16 B ‖ Argon2id-Hash 32 B), feste Parameter (p=2, t=5, m=64 MiB), Klasse `CryptoService` | `Services/CryptoService.cs` |
| Passwortregeln | Länge 10 bis 50, nur im `UsersController` geprüft | `Controllers/UsersController.cs` |
| Login | `POST /auth/login`, Timing-Angleichung für unbekannte Benutzer (Dummy-Hash), Lockout **im Speicher** pro Benutzername + Client-IP (bewusst nicht pro Konto, siehe Changelog 1.9.1) | `Controllers/AuthController.cs`, `Security/*` |
| 2FA | TOTP (`Otp.NET`), Secret verschlüsselt, Replay-Schutz über `TotpLastUsedStep`, 10 Recovery-Codes (gehasht, Tabelle `UserRecoveryCodes`), Challenge-Token, separate Sperre pro Konto | `Services/TwoFactorService.cs`, `TwoFactorController.cs` |
| Sitzung | JWT (HS256, 8 h) im httpOnly-Cookie `uv_auth` (SameSite=Strict) **oder** `Authorization: Bearer`; CSRF-Header `X-UV-CSRF` bei Cookie + unsicheren Methoden | `Services/JwtService.cs`, `Security/AuthCookie.cs`, `Startup.cs` |
| Sitzungswiderruf | Claim `session_version` wird bei **jeder** Anfrage gegen `Users.session_version` geprüft (`OnTokenValidated`); Logout, Passwortwechsel und 2FA-Änderung erhöhen den Zähler | `Startup.cs` Zeilen 129 bis 150 |
| Erstbenutzer | `DefaultDataSeeder` legt beim Start `Admin` / `admin123` mit **fester GUID** an, wenn es keinen Benutzer gibt | `Services/DefaultDataSeeder.cs`, `Program.cs` |
| Fehlt | Passwort-Reset per E-Mail, E-Mail-Bestätigung, Einladungen, „Passwort ändern erzwingen“, Self-Service-Registrierung (SaaS braucht das teils) | – |

### 1.3 Backup und Restore heute

* `BackupController` (`GET /backup`, `GET /backup?full=true`, `POST /backup/restore`) ist `ADMIN`-only und mit
  `[DisabledInDemo]` markiert.
* `BackupService` ruft **`pg_dump`/`psql` als Kindprozess** auf, fest verdrahtet mit Host `db` und den Konfigurationsschlüsseln
  `ConnectionStrings:DbUser|Database|DbPassword`. Voll-Backup = ZIP mit `database.sql` + Belegdateien.
* Restore nimmt beliebige hochgeladene SQL-Dateien bis 10 GB an und führt sie mit der DB-Rolle der Anwendung aus. Die
  Absicherung (`PsqlRestoreInput`, `\restrict`-Modus) schützt gegen Shell-Ausbruch, **nicht** dagegen, dass SQL beliebige
  Daten in der Datenbank schreibt. In einer Mehrmandanten-Umgebung wäre das ein Mandanten-Ausbruchspfad.
* Zusätzlich existiert ein Container `db-backup` in den Compose-Dateien (täglicher `pg_dump`, 30 Tage Aufbewahrung).
* Das Image installiert `postgresql-client-17` (`backend/Dockerfile`).

### 1.4 Datenmodell: wo „ein Verein“ implizit eingebaut ist

Die Anwendung kennt keinen Mandanten. Alles, was „es gibt genau einen Verein“ voraussetzt, ist unten aufgeführt.

**Singleton-Tabellen** (es wird jeweils die erste Zeile gelesen, kein Schlüssel):

| Tabelle | Inhalt | Zugriff (Auswahl) |
|---|---|---|
| `CreditorConfigs` | Vereinsname, IBAN/BIC (verschlüsselt), Gläubiger-ID, Adresse, Steuernummer | `CreditorConfigController`, `ClubIdentityService`, SEPA |
| `WebPageConfigs` | Seitenname, Logo, Selbstanmeldung an/aus, `PublicBaseUrl` | `WebPageConfigController`, `SelfEnrollmentController`, `CalendarFeedController` |
| `MailSettings` | SMTP/IMAP inkl. Passwort | `MailController`, `MailService`, Benachrichtigungsdienste |
| `CalendarSettings` | Öffentlicher Kalender, Titel, Schlüssel | `CalendarSettingsController`, `PublicCalendarController` |
| `LinkSettings` | Navigationslinks | `LinkController` |

**Feste GUIDs im Code** (`Program.cs`): `AdminUserId`, `ContributionPlanDefaultId`, fünf `MemberCategories*`-IDs. Diese
werden als Primärschlüssel geseedet. **In einer gemeinsamen Datenbank kollidieren sie beim zweiten Mandanten.** Verwendet werden sie
in `MembersController` (Zeilen 71, 155) und `MailController` (Zeilen 64, 143) für den Pseudo-Filter „Alle“
(`MemberCategoriesAll`), in `ImportController` (Zeilen 423, 450) für Standardplan/Kategorie „Student“, im `DefaultDataSeeder` und in
`DemoDataService`. Das Frontend (`frontend/src`) kennt keine dieser GUIDs, nur `frontend/e2e/BackendClient.ts`. Ersatz: Lookup über
den schon vorhandenen Schlüssel `MemberCategoryEntity.Category` (`ALL`, `STUDENT`, …) bzw. ein Kennzeichen am Beitragsplan (F4 S9).

**Fortlaufende Nummern und Eindeutigkeit** (gelten implizit pro Verein und müssen **pro Mandant** gelten):
`BookingNumbers(Year, Kind, Sequence)` unique, `PaymentAcknowledgements(Year, Sequence)` unique, `Members.MemberNumber` (kein
DB-Index), `Users.Username` (nur im Code geprüft, kein DB-Index), `CalendarFeedTokens.TokenHash` unique (zufällig, darf global
eindeutig bleiben), `FirmwareVersions.Version` unique (global, siehe 1.5). `BookingNumberService` vergibt Nummern über
`MAX(Sequence)+1` mit höchstens 3 Wiederholungen bei Unique-Verletzung (`MaxNumberingAttempts`). Das funktioniert pro Mandant, **wenn**
der Unique-Index `tenant_id` enthält und die Abfrage durch den Mandantenfilter eingeschränkt ist; sonst würden Mandanten sich gegenseitig
Nummern wegnehmen und lückenlose Nummernkreise brächen (steuerlich relevant, Changelog UV-68).

**Soft Delete über globale Query Filter** (`DeletedAt == null`) auf `Users`, `ContributionPlans`, `MemberCategories`,
`ReceiptCategories`, `IncomeCategories`, `CalendarEvents`, `CalendarCategories`, `CalendarEventParticipants`,
`CalendarEventSubscriptions`, `Notifications`. An 13 Stellen wird `IgnoreQueryFilters()` verwendet
(`AuditController`, `CalendarCategoriesController`, `CalendarEventsController`, `ReceiptCategoriesController`,
`IncomeCategoriesController`, `DefaultDataSeeder`, `IncomeService`, `EurExportService`, `CalendarReminderService`).
Das ist für die gemeinsame Datenbank zentral: **Ein Mandantenfilter als globaler Query Filter würde von
`IgnoreQueryFilters()` mit abgeschaltet.** EF Core 9 hat keine benannten Filter, ab EF Core 10 kann man gezielt nur den
Soft-Delete-Filter lösen. Zusätzlich gilt: **`DbSet.FindAsync(id)` wendet keine globalen Query Filter an** (in EF Core ist das bekanntes Verhalten, in F6 per
Test zu belegen). `FindAsync` wird u. a. in `UsersController`, `CreditorConfigController`, `WebPageConfigController` und `LinkController`
verwendet. Ohne Ersatz wäre dort ein Zugriff auf Datensätze fremder Mandanten über deren GUID möglich.

**Verschlüsselte Felder** (`CryptoService`, AES mit globalem `CRYPTO_KEY`, HMAC mit `HMAC_KEY`): IBAN/BIC,
Benutzer-E-Mail, TOTP-Secret, Mail-Passwörter (weitere Felder, z. B. in `MemberEntity`, im Inventar F0 S2 prüfen). Ein globaler Schlüssel für alle Mandanten wäre
datenschutzrechtlich und für Mandantenlöschung ungünstig, **in einer gemeinsamen Datenbank noch mehr** (siehe ADR-6).

### 1.5 Globaler Zustand außerhalb der Datenbank

| Element | Ort | Problem im Multi-Tenant-Betrieb |
|---|---|---|
| In-Memory-Lockout | `LoginAttemptTracker`, `AccountLockoutTracker` (Singletons, `ConcurrentDictionary`) | Schlüssel ohne Mandant; zusätzlich nicht für mehrere Instanzen geeignet |
| Mail-Warteschlange | `CalendarMailQueue` (Singleton, Channel, Limits pro Akteur) | Jobs enthalten nur User-IDs; ohne Mandantenkontext nicht zustellbar |
| Hintergrunddienste | `ContributionBackgroundService` (stündlich), `FirmwareCheckBackgroundService`, `PendingSelfEnrollmentCleanupService`, `CalendarMailBackgroundService`, `CalendarReminderBackgroundService`, `DemoResetBackgroundService` | Jeder erzeugt **einen** Scope und arbeitet auf **einer** Datenbank. Muss pro Mandant iterieren |
| SignalR | `EmailProgressHub` (`[Authorize]`), Versand gezielt über `Clients.Client(connectionId)` | Gut: keine Broadcasts gefunden. Die ConnectionId ist nicht an den Mandanten gebunden; Hub muss Tenant-Prüfung bekommen |
| Dateispeicher (Belege) | `ReceiptService`: flache Dateien `RECEIPT_STORAGE_PATH/<ReceiptFile.Id>`, Metadaten (`content_type`, `position`) in `ReceiptFiles` | Kein Mandantenpräfix, kein Objektspeicher, keine Größe/Prüfsumme in der DB, Backup zippt das ganze Verzeichnis. Siehe 1.8 und ADR-10 |
| Konfiguration | `IConfiguration`-Schlüssel: `Jwt:Key`, `Jwt:Issuer`, `CRYPTO_KEY`, `HMAC_KEY`, `TwoFactor:Issuer`, `ConnectionStrings:*`, `Cors:AllowedOrigins`, `RateLimiting:*`, `Version`, `Demo:Enabled`, `RECEIPT_STORAGE_PATH` | Alles global |
| CORS | Statische Liste in `Startup.cs` | Frontend ruft immer `/api` auf demselben Origin auf, CORS ist im Normalfall nicht entscheidend |
| Client-IP | `ForwardedHeaders` nur `X-Forwarded-For` (aus `X-Real-IP`), vertraut nur privaten Netzen | `X-Forwarded-Host`/Proto für die Mandantenerkennung fehlt |
| Rate Limiting | Fixed-Window pro IP (`self-enrollment`, `auth-login`, `calendar-feed`, `public-calendar`) | Ohne Mandantenbezug; viele Mandanten hinter einer IP (Uni-Netz) |
| Firmware-/Versionsprüfung | `FirmwareService` fragt GitHub und mailt Admins bei neuer Version; `FirmwareVersions` global | Im SaaS sinnlos bzw. störend (Admins sollen keine Updates installieren) |
| Datenbankstart | `db.Database.Migrate()` + `DefaultDataSeeder.Seed` beim Start | Muss in Managed durch den Plattform-Worker laufen, nicht durch jede App-Instanz |
| Datenbank-Provider | Npgsql **oder** SQLite je nach Connection-String (`"Data Source"`) | SQLite bleibt für Tests/Entwicklung (dort nur EF-Filter, **keine** Row Level Security); Mehrmandanten-Betrieb nur mit PostgreSQL |

### 1.6 Öffentliche (nicht angemeldete) Endpunkte

Hier ist die Mandantenerkennung nicht über das Token möglich und muss aus der **Anfrage** kommen (Host/Subdomain):

* `GET /self-enrollment/form-data`, `POST /self-enrollment`, `POST /self-enrollment/confirm`
* `GET /public/calendar/info|events|feed.ics` (Schlüssel aus `CalendarSettings`)
* `GET /calendar/feed/{token}.ics` (persönlicher Token, Hash eindeutig; **ohne Mandant ist der Token mehrdeutig**)
* `GET /web-page-config` (Branding, Demo-Flag), `POST /auth/login`, `/auth/login/2fa`, `/health`

### 1.7 Grenzen dieser Analyse

Geprüft: `Program.cs`, `Startup.cs`, `AppDbContext`, Auth-, User-, Backup-Controller, `JwtService`, `CryptoService`,
`BackupService`, `ReceiptService`, Singleton-Entities, Hosted Services (Struktur), `docker-compose-prod.yml`, `nginx.conf`,
`CHANGELOG.md`, Frontend-`api.ts`. **Nicht** Zeile für Zeile geprüft: alle 31 Controller, `MemberService`/`SepaService`,
Frontend-Seiten, `docker-compose-update.yml` im Detail, CI-Workflows, Lizenzen aller Abhängigkeiten. In F0 steht dafür
ein Inventar-Schritt, der diese Lücken systematisch schließt.

### 1.8 Belege heute

| Aspekt | Ist | Fundstelle |
|---|---|---|
| Modell | `ReceiptEntity` (Betrag, Datum, Lieferant, Kategorie, Zahlart, `Paid`, `PaymentDate`, Benutzer) mit 0..n `ReceiptFileEntity` (`ContentType`, `Position`) | `UniVerein.DAL/Entities/Receipt*.cs` |
| Speicherort | Datei `RECEIPT_STORAGE_PATH/<ReceiptFile.Id>` (Standard `/app/receipts`, Compose-Volume `./receipts`), ohne Endung, ohne Unterordner | `Services/ReceiptService.cs` |
| Grenzen | 10 MB je Datei (`MaxFileSizeBytes`), Dateityp per Signaturprüfung (`FileSignatureHelper`), nginx `client_max_body_size 100M` | `ReceiptService`, `Helper/FileSignatureHelper.cs`, `nginx.conf` |
| Zugriff | Nur über Controller (Authentifizierung nötig), Dateiname = GUID; kein öffentlicher Link | `ReceiptsController` |
| Export | ZIP aller Belege samt CSV (`/receipts/export`), Voll-Backup zippt das Verzeichnis | `ReceiptsController`, `BackupService` |
| Verknüpfung | Buchungsnummer `A-YYYY-NNNN` wird beim Bezahlen vergeben (`BookingNumbers.ReceiptId`); EÜR, Finanzauswertung und Beleg-Export stützen sich darauf | `BookingNumberService`, `EurExportService` |
| Konsistenz | Datei und Datenbankzeile werden nicht atomar geschrieben; es gibt keine Prüfsumme, keinen Waisen-Check, keine Größenangabe in der DB | – |
| Verlust-/Löschverhalten | `DeleteFiles` löscht Dateien physisch; Datensätze sind Soft Delete | `ReceiptService.DeleteFiles` |

Für ein SaaS heißt das: Der Dateispeicher braucht Mandantenisolation, Quoten, Prüfsummen, Aufbewahrung (Belege sind steuerlich
relevant) und einen Ablauf, der Datenbank-Wiederherstellung und Dateien **gemeinsam** konsistent hält (ADR-10).

---

## 2. Zielbild und Anforderungen

### 2.1 Betriebsmodi

```
                     ┌────────────────────────────── Open Source (Apache-2.0) ───────────────────────────┐
                     │  UniVerein.Core (Controller, Services, DAL, Identity, Erweiterungsverträge)       │
                     │                                                                                    │
  Standalone         │  UniVerein.Api  = Host                                                             │
  (wie heute)        │    Edition = Standalone, 1 Mandant "default", Backup/Restore für ADMIN an         │
                     └────────────────────────────────────────────────────────────────────────────────────┘

                     ┌──────────────────────── geschlossen (proprietär) ──────────────────────────────────┐
  Managed (SaaS)     │  TenantHost + PlatformHost = eigene Hosts, Core als NuGet-Paket (ADR-11)          │
                     │    Edition = Managed, N Mandanten, Backup/Restore für Admins AUS                  │
                     │  + Control Plane, Verwaltungs-App (SPA), zusätzliche APIs (/cloud, /platform)     │
                     └────────────────────────────────────────────────────────────────────────────────────┘
```

### 2.2 Funktionale Anforderungen

* **A1** Standalone verhält sich nach jedem Migrationsschritt für Bestandsinstallationen funktionsgleich (Update über die
  vorhandenen Compose-Wege), mit dokumentierten Hinweisen im `CHANGELOG.md`.
* **A2** Im Managed-Modus gibt es für Mandanten-Admins **keine** Backup-/Restore-/Dump-Funktion (weder UI noch API).
* **A3** Nur ein **Plattform-Superuser** (nicht Teil eines Mandanten) darf Mandanten anlegen, ändern, sperren, löschen,
  sichern, wiederherstellen und exportieren.
* **A4** Alle Mandanten- und Plattform-Benutzer laufen über ASP.NET Core Identity.
* **A5** Mandantenisolation in **einer gemeinsamen Datenbank**: Kein Datensatz, keine Datei (Beleg), kein Cache-Eintrag,
  kein Log-Inhalt und keine SignalR-Nachricht eines Mandanten ist für einen anderen sichtbar, auch bei einem Programmierfehler im Kern.
* **A6** Mandanten-Lebenszyklus: anlegen, aktivieren, sperren, reaktivieren, Löschung mit Karenzzeit, endgültige Löschung.
* **A7** Der Kern bleibt **vollständig** nutzbar und baubar ohne das geschlossene Repo.
* **A8** Bestandskunden können ein Standalone-Backup in einen Managed-Mandanten importieren (Onboarding) und umgekehrt
  einen Export erhalten (Datenportabilität).
* **A9** Belege: jeder hochgeladene Beleg ist einem Mandanten fest zugeordnet, mit Größe und Prüfsumme verzeichnet, nach
  Datenbank-Wiederherstellung vollständig vorhanden (keine Datenbankzeile ohne Datei) und wird nicht vor Ablauf der Aufbewahrungsfrist
  endgültig gelöscht. Beleg-Export (ZIP) und Buchungsnummern bleiben unverändert.
* **A10** Einzelner Mandant wiederherstellen, exportieren, verschieben und löschen, obwohl alle in einer Datenbank liegen.

### 2.3 Nicht-funktionale und rechtliche Anforderungen

* Mandantentrennung muss **auch bei Programmierfehlern im Kern** schwer zu durchbrechen sein (Defense in Depth in einer gemeinsamen
  Datenbank: EF-Filter, Schreibwächter, PostgreSQL Row Level Security, kein Superuser und kein `BYPASSRLS` für die App-Rolle, Tests, Analyzer).
* Der SaaS-Betreiber ist **Auftragsverarbeiter** (Art. 28 DSGVO): Verzeichnis, AV-Vertrag, TOMs, Unterauftragnehmer,
  EU-Hosting, Löschkonzept. Es werden Mitgliedsdaten, IBAN/Mandate und Finanzdaten verarbeitet (hoher Schutzbedarf).
* Aufbewahrungspflichten (Buchungsnummern, Quittungen, EÜR) stehen im Spannungsfeld mit Löschpflichten. Das
  Löschkonzept (F16) muss das klären (Sperrfrist, Export vor Löschung).
* Verfügbarkeitsziel, RPO/RTO: Vorschlag zu Beginn **RPO ≤ 15 min, RTO ≤ 4 h** (PITR), später schärfen.
* Der Core darf keine Telemetrie „nach Hause“ senden. Plattform-Metriken entstehen ausschließlich im geschlossenen Teil.

### 2.4 Nicht-Ziele (vorerst)

* Mandantenübergreifende Benutzerkonten / SSO über Vereine hinweg (siehe 3.4, später über OIDC im geschlossenen Teil).
* Mehrere Vereine in einer Standalone-Installation.
* Eine Datenbank oder ein Schema **je Mandant** (verworfen laut Vorgabe, siehe ADR-2). Die Architektur lässt aber „Shards“ zu: mehrere Datenbanken
  gleicher Struktur, ein Mandant liegt in genau einer (F15).
* Eigene Zahlungsabwicklung (Billing über einen Dienstleister wie Stripe/Mollie).

### 2.5 Regeln für den Open-Core-Schnitt

1. **Kein Verweis vom offenen auf den geschlossenen Code**, auch nicht per Reflection oder Namenskonvention.
2. Der Kern definiert **Verträge** (Interfaces, Optionsklassen, Events). Der geschlossene Teil **ersetzt** Implementierungen
   über DI. Es gibt keine `if (isCloud)`-Zweige im Kern, sondern Capabilities (`IFeatureGate`).
3. Jede Funktion, die Standalone-Nutzer brauchen, bleibt im Kern (kein „Open-Core-Bait“: Backup, 2FA, SEPA, EÜR usw. bleiben offen).
   Geschlossen sind nur: Mandantenverwaltung, Provisioning, Billing, Plattform-Identität/-Konsole, Plattform-Backup,
   Objektspeicher-/KMS-Adapter, Betriebsautomatisierung.
4. Verträge sind **API-Oberfläche**: SemVer, Änderungen im `CHANGELOG.md`, Contract-Tests im Kern, die das geschlossene
   Repo gegen seine eigenen Implementierungen wiederverwenden kann.
5. Lizenz-/Namensfragen früh klären (ADR-9).

---

## 3. Architekturentscheidungen (ADR)

### ADR-1: Abhängigkeitsrichtung und Hosting-Modell

**Entscheidung:** Das geschlossene Repo enthält **eigene, dünne Hosts** (`UniVerein.Cloud.TenantHost`, `UniVerein.Cloud.PlatformHost`, siehe ADR-11), die die Kernbibliothek **als NuGet-Paket**
einbinden (`services.AddUniVereinCore(...)`, `app.UseUniVereinCore()`, `app.MapUniVereinCore()`) und ihre
Implementierungen registrieren.

**Alternativen:**

| Alternative | Bewertung |
|---|---|
| Plug-in-Assembly, die der offene Host zur Laufzeit lädt (oder das Cloud-Paket als Abhängigkeit des offenen `UniVerein.Api`) | Der offene Host bekommt entweder Lade-/Sicherheitslogik für fremden Code oder einen Verweis auf geschlossenen Code (verletzt Regel 1 aus 2.5); Versionskonflikte; schwer testbar. Verworfen. Das gleiche Ergebnis erreicht man, indem ein **eigener dünner Host** beide Pakete einbindet (ADR-11). |
| Fork des Kerns mit privaten Änderungen | Dauerhafter Merge-Aufwand, driftet auseinander. Verworfen. |
| Monorepo mit `/cloud` als privatem Ordner | Nicht möglich bei öffentlichem Repo. Verworfen. |

**Folge:** `UniVerein.Api` muss in eine **wiederverwendbare Bibliothek** (Controller als `ApplicationPart`) plus einen
dünnen Standalone-Host zerlegt werden (F5).

### ADR-2: Mandantenstrategie (Revision 2: eine gemeinsame Datenbank)

**Vorgabe:** Alle Mandanten liegen in **einer** Datenbank. Damit scheiden „Datenbank je Mandant“ und „Schema je Mandant“ aus. Übrig bleiben:

| | A: Silo (Instanz je Kunde) | **C: Gemeinsame DB, gemeinsames Schema, `tenant_id`** |
|---|---|---|
| Verhältnis zur Vorgabe | verstößt (eine DB je Kunde), nur als **Übergang** | erfüllt |
| Änderung am Kern | fast keine | **hoch**: ca. 30 Entities, Indizes, Seeds, Filter, `FindAsync`-Stellen (F4) |
| Isolation | sehr stark | von Code **und** Datenbank (RLS) abhängig, deshalb sechs Schutzschichten (s. u.) |
| Eindeutigkeiten/Zähler (Buchungs-, Quittungsnummern) | unverändert | Indizes um `tenant_id` erweitern |
| Feste Seed-GUIDs | unverändert | kollidieren, Umbau nötig (F4 S9) |
| Backup/Restore/Export/Löschung je Mandant | trivial | **braucht eigenes Werkzeug** (Mandanten-Paket, F10) |
| Migrationen | N Instanzen | **ein** Lauf |
| Ressourcen je Mandant | hoch | sehr niedrig |
| Connection-Pools | je Instanz | **ein** Pool, kein Pool-Wildwuchs |
| Blast Radius bei DB-Ausfall | ein Kunde | **alle Mandanten** (HA und PITR nötig) |
| Skalierung | ca. 10 bis 50 Kunden (Richtwert) | sehr hoch; Tabellen später nach `tenant_id` partitionierbar, Ausweichen auf weitere DBs (Shards) möglich |

**Empfehlung: C mit A als Übergangsphase.** A (Silo) ist bis F7 ein legitimer Weg zu ersten Kunden. Er verletzt die Vorgabe nur vorübergehend und wird mit
dem Mandanten-Paket (F17) in die gemeinsame Datenbank migriert.

**Technische Ausgestaltung von C („Gürtel und Hosenträger“):**

1. **Markierung.** Schnittstelle `ITenantEntity` (`Guid TenantId`). Jede Entity ist entweder mandantenbezogen oder mit `[GlobalEntity]`
   ausdrücklich global (z. B. `FirmwareVersions`). Ein Test schlägt fehl, wenn eine Entity weder noch ist (F4 S2).
2. **EF-Filter.** Je Entity zwei **benannte** Query Filter (EF Core 10): `SoftDelete` und `Tenant`. Der Mandantenwert kommt aus einer Eigenschaft des
   `AppDbContext` (`CurrentTenantId`, gesetzt aus `ITenantContext` beim Erzeugen des Scopes). `IgnoreQueryFilters(["SoftDelete"])` löst nur den
   Soft-Delete-Filter. Den Mandantenfilter kann nur ein ausdrücklich benannter, im Kern nicht vorhandener Plattformzugang lösen.
3. **Schreibwächter in `SaveChangesAsync`.** Neue Zeilen bekommen `TenantId` automatisch. Änderungen oder Löschungen an Zeilen, deren `TenantId` vom aktuellen
   Mandanten abweicht, werfen eine Ausnahme; `TenantId` ist nach dem Anlegen unveränderlich. Verhindert auch, dass ein fremder Elternsatz angehängt wird.
4. **Indizes.** Alle Unique-Indizes enthalten `tenant_id` (`BookingNumbers`, `PaymentAcknowledgements`, Identity-Benutzername/E-Mail, Singleton-Tabellen als
   partieller Unique-Index `WHERE deleted_at IS NULL`). Häufig genutzte Indizes beginnen mit `tenant_id`. Reine Zufalls-Token (`CalendarFeedTokens.TokenHash`) bleiben global eindeutig.
5. **PostgreSQL Row Level Security (nur Managed).** Policy je Tabelle: `tenant_id = current_setting('app.tenant_id', true)::uuid`, `FORCE ROW LEVEL SECURITY`.
   Die App-Rolle ist weder Eigentümerin noch `BYPASSRLS`. Ein `DbConnectionInterceptor` setzt `app.tenant_id` beim Öffnen der Verbindung und
   setzt es beim Zurückgeben zurück; **fehlt der Wert, sieht die Abfrage keine Zeilen** (fail closed). SQLite hat keine RLS; dort schützen EF-Filter und Tests (Standalone, Entwicklung).
   Die Policies werden **nicht in den Kern-Migrationen** angelegt (Standalone braucht sie nicht, und sie würden den Eigentümer behindern), sondern aus dem EF-Modell
   generiert (`TenantRlsScriptGenerator` im Kern) und vom Cloud-Deployment nach jeder Migration angewendet. Der Cloud-Host **startet nicht**, wenn
   eine mandantenbezogene Tabelle keine Policy hat.
6. **Rollen.** `app_tenant` (nur DML, RLS greift), `app_migrator` (DDL, Eigentümer), `platform_worker` (`BYPASSRLS`, ausschließlich Worker/Plattform-API für Provisioning,
   Mandanten-Paket, Löschung, Metering; jede Nutzung wird protokolliert), `catalog_reader` (liest nur das Schema `platform`).
7. **Tests.** Isolationstests (F6), Architekturtests, ein Schematest (jede Mandantentabelle hat `tenant_id` NOT NULL, führenden Index und RLS-Policy), Analyzer-Verbote (`FindAsync`, `IgnoreQueryFilters()` ohne Namen, unkontrollierte Raw-SQL-Aufrufe).

**Optionale Härtung (F6 S8):** zusammengesetzte Fremdschlüssel `(tenant_id, parent_id)` → `(tenant_id, id)` für die wertvollsten Beziehungen
(`Contributions→Members`, `Receipts→ReceiptCategories`, `Incomes→IncomeCategories`). Grund: Fremdschlüsselprüfungen laufen in PostgreSQL ohne RLS; nur der Schreibwächter
und diese Härtung verhindern einen Kind-Satz, der auf einen Eltern-Satz eines anderen Mandanten zeigt.

**Folgen und Nebenwirkungen:**

* `tenant_id` steht auch in Standalone-Datenbanken (konstanter Standardmandant `00000000-0000-0000-0000-000000000001`, Backfill in der Expand-Migration). Standalone-Nutzer merken nichts.
* Der Katalog (Mandanten, Domains, Pläne, Plattform-Benutzer) liegt in **demselben Cluster/derselben Datenbank, Schema `platform`**, mit eigenen Rollen; die Tenant-App-Rolle hat darauf keine Rechte.
* Hintergrunddienste brauchen eine Mandantenliste (Katalog) und setzen den Mandantenkontext je Scope.
* Rauschende Nachbarn: Statement-Timeouts, Rate-Limits, Plan-Limits und später Partitionierung (F15).
* Jeder zukünftige Entwickler muss neue Tabellen klassifizieren; der Test erzwingt das.

### ADR-3: Identity-Strategie

**Entscheidung:**

1. Der Kern nutzt `Microsoft.AspNetCore.Identity.EntityFrameworkCore` mit `IdentityUserContext<UserEntity, Guid>`
   (ohne Rollen-Tabellen) und `AddIdentityCore<UserEntity>()` + `AddSignInManager()`.
2. Bestehende Tabelle `Users` und GUID-Primärschlüssel bleiben, damit alle Fremdschlüssel (Belege, Audit-Log,
   Kalender, Benachrichtigungen, Einstellungen) unverändert weiterlaufen.
3. **Rolle bleibt vorerst eine Spalte** (`Role`), die ein eigener `IUserClaimsPrincipalFactory` in `ClaimTypes.Role`
   übersetzt. Die vorhandenen `[Authorize(Roles = ...)]`-Attribute bleiben. Echte `AspNetRoles` sind ein späterer,
   optionaler Schritt (F3, Stufe „Rollen“).
4. **Benutzer sind mandantenlokal.** Dieselbe Person in zwei Vereinen hat zwei Konten (zwei Zeilen in `Users` mit unterschiedlicher `tenant_id`). Das hält den Kern einfach und passt zur
   mandantenbezogenen Datenhaltung. Ein mandantenübergreifender Login (OIDC-Anbieter der Plattform) ist
   eine spätere Erweiterung im geschlossenen Teil.
5. **Plattform-Superuser sind eine eigene Identity** (eigene Datenbank „Control Plane“, eigenes Schema, eigener
   Cookie-/Token-Name und -Issuer, MFA-Pflicht). Sie sind **nie** Zeilen in einer Mandanten-`Users`-Tabelle. Support-Zugriff
   auf einen Mandanten erfolgt über ein zeitlich begrenztes, protokolliertes Impersonation-Token (F9).

**Kompatibilitätsdetails (alle aus dem Ist-Code abgeleitet):**

| Thema | Entscheidung |
|---|---|
| Passwort-Hash | Eigener `IPasswordHasher<UserEntity>`: verifiziert das Altformat (Salt ‖ Hash) und das neue, **versionierte** Format (z. B. `v2$m=65536,t=5,p=2$salt$hash`). `VerifyHashedPassword` liefert `SuccessRehashNeeded` für Altformate, Identity schreibt beim nächsten Login automatisch neu. Argon2id bleibt der Algorithmus (kein Wechsel auf PBKDF2). |
| Passwortlänge | Mindestens 10 beibehalten, **Maximum von 50 anheben (z. B. 128)**; Argon2id-Aufwand pro Login mit globalem Parallelitätslimit absichern (SemaphoreSlim), sonst ist langes Passwort + viele Logins ein DoS-Vektor (64 MiB pro Hash). |
| Benutzername | Identity erzwingt Eindeutigkeit über `NormalizedUserName`. **Mit F4a vor F3 (empfohlen) wird der Unique-Index gleich als `(tenant_id, normalized_user_name)` angelegt** (analog E-Mail); andernfalls ersetzt F4 ihn später. `UserManager.FindByNameAsync` läuft über den gefilterten `Users`-Set und ist damit automatisch mandantenbezogen; Login ist ohne aufgelösten Mandanten nicht möglich. Vor der Migration prüfen, ob es Bestandsduplikate nur in der Groß-/Kleinschreibung gibt. `AllowedUserNameCharacters` leeren, damit bestehende Namen weiter gültig sind. |
| E-Mail | Bleibt **verschlüsselt** gespeichert. `NormalizedEmail` wird ein HMAC-Wert (`CryptoService.Hash` existiert bereits) über einen eigenen `ILookupNormalizer`, damit Suche/Eindeutigkeit funktionieren, ohne Klartext-E-Mails in der DB. |
| Lockout | Identity-Lockout wird **nicht** für Passwortfehler genutzt (`CheckPasswordSignIn(..., lockoutOnFailure: false)`). Grund: Changelog 1.9.1 hat Lockout pro Konto bewusst abgeschafft, weil ein Angreifer sonst Konten sperren kann. Die vorhandenen Tracker (Benutzername + IP) bleiben, später auf verteilten Speicher umstellbar. Die Spalten `failed_attempts` etc. werden nur für die 2FA-Kontosperre weiterverwendet oder entfernt. |
| 2FA/TOTP | Eigener `IUserTwoFactorTokenProvider` bzw. Wrapper um `TwoFactorService`, damit Replay-Schutz (`TotpLastUsedStep`) erhalten bleibt (Identitys Standard-Provider hat keinen). Secret bleibt in der verschlüsselten Spalte (`IUserAuthenticatorKeyStore` im eigenen Store überschrieben). |
| Recovery-Codes | `IUserTwoFactorRecoveryCodeStore` im eigenen `UserStore` auf die vorhandene Tabelle `UserRecoveryCodes` (gehasht) abbilden. Identitys Standardablage (Klartext in `AspNetUserTokens`) wird **nicht** übernommen. |
| Sitzungswiderruf | `SessionVersion` wird durch den **SecurityStamp** ersetzt (`UpdateSecurityStampAsync` bei Logout, Passwort- und 2FA-Änderung). Die Prüfung in `OnTokenValidated` vergleicht den Stamp-Claim. Alle Sessions werden einmal ungültig (Changelog-Hinweis wie bei UV-29/UV-67). |
| Token-Form | **JWT im Cookie + Bearer bleibt** (API-Clients, bestehende Clients). Identity liefert Benutzer, Hash, Stamp, 2FA, Tokens; `JwtService` stellt weiterhin aus. Ein Wechsel auf Identity-Cookie-Auth ist möglich, aber kein Muss und bricht Bearer-Clients. |
| Soft Delete | `UserEntity` kann nicht mehr von `BaseEntity` erben (einfache Vererbung). Lösung: Interface `ITrackedEntity` (`Id`, `CreatedAt`, `DeletedAt`) und `SaveChangesAsync` prüft das Interface statt `BaseEntity`. Query Filter und Audit-Anzeige „gelöschter Benutzer“ bleiben. |
| Neue Flows | Passwort-Reset und Einladung per E-Mail (über `IEmailSender<UserEntity>`), „Passwort muss geändert werden“ (ersetzt die Dauer-Gefahr durch `admin123`), E-Mail-Bestätigung. Benutzer ohne E-Mail behalten den Admin-Reset. |
| Data Protection | Identity-Tokens (Reset, Bestätigung) nutzen ASP.NET Data Protection. Der Schlüsselring muss **persistiert** werden (heute wäre er im Container flüchtig). Vorschlag: eine als `[GlobalEntity]` markierte Tabelle `DataProtectionKeys` (Schlüsselring gilt für die ganze Anwendung, nicht je Mandant); sie wird dadurch Teil des DB-Backups und wird mit einem Plattformschlüssel geschützt (Managed: KEK aus dem KMS). |
| EF-Version | `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 10.x setzt EF Core 10 voraus; aktuell EF Core 9.0.21 / Npgsql 9.0.4. **EF Core 10 + Npgsql 10 Upgrade als Vorstufe** (F0), das bringt zusätzlich benannte Query Filter. |

### ADR-4: Edition und Capabilities statt Build-Varianten

Der Demo-Modus (`DemoMode`, `[DisabledInDemo]`, `Demo__Enabled`) ist bereits ein Capability-System in Miniatur. Er wird
verallgemeinert:

* `IEditionInfo` (`Standalone`, `Managed`, `Demo`) und `IFeatureGate` mit Capabilities, z. B. `Backup`, `Restore`,
  `VersionCheck`, `UserManagementCreate`, `MailSettingsEdit`, `TwoFactor`, `PublicCalendar`, `SelfEnrollment`.
* Attribut `[RequiresFeature(Feature.Backup)]` löst `[DisabledInDemo]` ab (Demo wird eine Edition mit anderem Capability-Set).
* **Zwei Stufen:** (1) *Mapping*: Controller/Endpunkte, deren Capability fehlt, werden gar nicht gemappt
  (`ApplicationModel`-Convention). (2) *Laufzeit*: Zusätzlich Prüfung im Service (Defense in Depth).
* Das Frontend bekommt die Capabilities über `GET /web-page-config` (heute schon Demo-Flag) und blendet Menüs aus.

### ADR-5: Mandantenerkennung

Reihenfolge der Quellen, jeweils im geschlossenen Teil implementiert, im Kern nur über `ITenantResolver` eingehängt:

1. **Subdomain** `{slug}.app.beispiel.de` (Standard).
2. **Eigene Domain** (`verein.example.org`, Tabelle `TenantDomains`, Zertifikat über On-Demand-TLS/ACME).
3. Pfad-Präfix nur für Tests/Entwicklung.

Das Cookie bleibt **host-only** (kein `Domain`-Attribut), damit Cookies verschiedener Mandanten-Subdomains nie vermischt werden.
Das Token enthält den Claim `tid`; der Host-Auflöser und die Token-Prüfung müssen übereinstimmen, sonst 401.

### ADR-6: Schlüsselverwaltung

* Heute: globale `CRYPTO_KEY`, `HMAC_KEY`, `Jwt:Key` aus der Umgebung.
* Kern: `IKeyProvider` (Methoden z. B. `GetEncryptionKey()`, `GetHmacKey()`, `GetSigningKey()`), Default
  `ConfigurationKeyProvider` (liest die vorhandenen Variablen, **Standalone unverändert**).
* Managed: **Envelope Encryption**. Je Mandant ein Datenschlüssel (DEK), mit einem Masterschlüssel (KEK) im KMS/Vault
  umhüllt. Der Katalog speichert den umhüllten DEK. Vorteile: Rotation je Mandant, **Crypto-Shredding** (DEK löschen ⇒
  Backups des Mandanten unlesbar), kein Totalschaden bei Schlüsselverlust.
* `CryptoService` ist heute `AddScoped`; mit `IKeyProvider` bleibt das so. Statische Nutzung (`CryptoService.HashPassword`)
  ist unkritisch (kein Schlüssel).

### ADR-7: Backup ist Plattformaufgabe

* Core: `IBackupProvider` mit Standard `PgDumpBackupProvider` (heutiges Verhalten, `BackupController` bleibt).
* Managed: Capability `Backup`/`Restore` fehlt ⇒ Controller **nicht gemappt**; Managed-Image **ohne** `postgresql-client`.
  Kein Datei-Upload-Pfad mit 10 GB Limit (`nginx` `client_max_body_size 10G` entfällt). Besonders wichtig in der gemeinsamen Datenbank:
  ein hochgeladener Dump könnte **Daten aller Mandanten** überschreiben.
* **Zwei Sicherungsebenen der Plattform:**
  1. **Cluster-Ebene:** WAL-Archivierung und Basis-Backups (PITR) der gesamten Datenbank, plus nächtliche logische Voll-Dumps (verschlüsselt). Schützt vor Plattenverlust, Fehl-Migration, Ransomware.
  2. **Mandanten-Ebene:** das **Mandanten-Paket** (siehe unten). Es ist die einzige Möglichkeit, **einen** Mandanten zurückzuholen, ohne die anderen auf einen älteren Stand zu setzen.
* **Mandanten-Paket:** Bibliothek im Kern (`UniVerein.DAL`, ohne HTTP-Endpunkte), die über das EF-Modell alle `ITenantEntity`-Tabellen in Abhängigkeitsreihenfolge als NDJSON je Tabelle
  exportiert, plus Manifest (Schemaversion, Zeilenzahlen, Prüfsummen, Belegliste mit SHA-256) und die Belegdateien. Der Import prüft die Schemaversion, schreibt in einer Transaktion
  und ersetzt dabei die Zeilen des Zielmandanten (Löschen in umgekehrter Abhängigkeitsreihenfolge, dann Einfügen). Weil das Paket aus dem Modell erzeugt wird, bleibt es mit jeder neuen Tabelle korrekt;
  ein Test stellt sicher, dass jede mandantenbezogene Entity im Paket vorkommt.
  Es deckt ab: **Einzelwiederherstellung** (Cluster-Backup in eine Wegwerf-Datenbank zurückspielen, dort Paket des Mandanten ziehen, in die Produktion importieren), **Datenexport** (Art. 20 DSGVO),
  **Onboarding aus Standalone** (F17), **Verschieben in eine andere Datenbank** (Shard), **Löschung** (gleiche Reihenfolge, nur Löschen).
* Mandanten-Datenexport für den Kunden ist **kein** Backup-Endpunkt im Kern, sondern ein vom Plattform-Worker erzeugtes Paket, angestoßen per Antrag des Mandanten-Admins. Das ist die einzige Ausnahme von A2.
* Restore nur durch Superuser nach Vier-Augen-Freigabe (F10).

### ADR-8: Verteilung des Kerns an das geschlossene Repo

* **Von Anfang an NuGet** (Revision 3): Ab F5 S6 veröffentlicht das offene Repo `UniVerein.Abstractions`, `UniVerein.DAL`, `UniVerein.Core` und `UniVerein.Testing` auf nuget.org
  (zuerst als Vorabversionen `-preview.N`, mit F6 als `1.0`). Das geschlossene Repo konsumiert **ausschließlich Pakete**, so wie ein Fremdentwickler es auch täte. Das hält den Erweiterungsvertrag ehrlich.
* **Lokale Entwicklung:** Ein Schalter in `Directory.Build.props` (`UseLocalCore=true`) ersetzt die Paketreferenzen durch `ProjectReference` auf ein Geschwister-Verzeichnis; in CI ist er aus.
* Der Abstraktionsvertrag wird so klein und stabil wie möglich gehalten (`UniVerein.Abstractions`), damit das geschlossene Repo nicht bei jedem Kern-Release brechen muss.
* Details zu Paketzuschnitt, Feeds, Versionierung und Sichtbarkeit in ADR-11.

### ADR-9: Lizenz, Beiträge, Marke

* Apache-2.0 erlaubt die Nutzung in einem proprietären Dienst und ein proprietäres Add-on. Das ist ausdrücklich zulässig.
  Es gilt aber auch umgekehrt: **Jeder Dritte darf den Kern ebenfalls als SaaS anbieten.** Das Alleinstellungsmerkmal
  entsteht durch Betrieb, Plattform, Support, Marke, nicht durch den Kern.
* **Beiträge Dritter:** Ein CLA oder DCO (Developer Certificate of Origin) sollte *vor* größerem externem Beitragsaufkommen
  eingeführt werden. Ohne CLA können Beiträge nicht später unter anderer Lizenz neu angeboten werden.
* **Marke:** Name „UniVerein“ als Marke sichern (Apache-2.0 gewährt keine Markenrechte) und eine Markenrichtlinie ergänzen.
* **Abhängigkeiten:** `QuestPDF` (Community-Lizenz-Schwellen, Umsatzgrenze beachten), `ClosedXML`, `MailKit`,
  `Konscious.Argon2`: Lizenzen für **kommerziellen SaaS-Betrieb** prüfen (`THIRD-PARTY-NOTICES.md` existiert, aber QuestPDF
  hat eigene Bedingungen). Das ist eine Blockade-Prüfung vor dem Go-Live, nicht danach.
* Falls Schutz vor „Trittbrettfahrer-SaaS“ gewünscht ist: Lizenzwechsel (AGPL, BSL/Fair Source) wäre eine
  Grundsatzentscheidung außerhalb dieses Konzepts. Bestehende Veröffentlichungen unter Apache-2.0 bleiben Apache-2.0.

### ADR-10: Belege (Dateispeicher) in der gemeinsamen Datenbank-Architektur

**Anforderungen (A9):** Mandantenisolation, Konsistenz mit der Datenbank, Aufbewahrung, Größen-/Quotensteuerung, Integrität (Prüfsumme), Backup/Restore, Export, Löschung.

**Gemeinsamer Vertrag.** `IFileStorage` arbeitet mit einem logischen Schlüssel `(TenantId, FileId)` und Streams; kein Pfad verlässt die Implementierung. Metadaten in `ReceiptFiles` (neu:
`tenant_id`, `size_bytes`, `sha256`, `storage_kind`, `storage_key`, `uploaded_at`). Das Hochladen ist **Datei zuerst, dann Datenbankzeile in einer Transaktion**; ein Hintergrundjob räumt Dateien ohne Zeile
(älter als 24 h) auf und meldet Zeilen ohne Datei als Alarm.

**Optionen:**

| | O1 Dateisystem | O2 Objektspeicher (S3-kompatibel) | O3 In der Datenbank (`DbFileStorage`, `bytea` bzw. Large Object) |
|---|---|---|---|
| Einsatz | Standalone (wie heute) | Managed (Empfehlung für Dauerbetrieb) | Managed-Pilot oder Wunsch „wirklich alles in einer Datenbank“ |
| Mandantentrennung | Verzeichnis `tenants/{id}/` (nur Konvention) | Präfix `tenants/{id}/receipts/{fileId}`, IAM-Richtlinie, Bucket-Richtlinie | **RLS gilt auch für Dateien**, Löschung = `DELETE` |
| Konsistenz mit DB | keine Transaktion, Waisen möglich | keine Transaktion, Waisen-Job nötig | **transaktional**, ein PITR deckt Dateien mit ab |
| Backup | Verzeichnis zippen | Versionierung/Object Lock, Replikation | im Datenbank-Backup enthalten, **aber Backups/WAL wachsen stark** |
| Größe (Richtwert: 1.000 Mandanten × 200 Belege/Jahr × 1 MB) | – | ca. 200 GB/Jahr, günstig | ca. 200 GB/Jahr in der Datenbank: Backup-/Restore-Dauer, WAL, Cache-Verdrängung |
| Streaming/Speicher | Dateistrom | Dateistrom | Npgsql-Streaming nötig, Metadaten und Inhalt in **getrennten Tabellen**, damit Listen schnell bleiben |
| Aufwand | vorhanden | mittel (Adapter, Rechte, Lebenszyklus) | mittel (Tabelle, Streaming, Migration) |

**Empfehlung:** `IFileStorage` mit **drei Implementierungen** (`LocalFileStorage` im Kern, `DbFileStorage` im Kern, `S3FileStorage` im geschlossenen Teil). Das Feld `storage_kind` je Datei erlaubt
Mischbetrieb und späteres Verschieben ohne Bruch. Für den Pilot mit wenigen Mandanten ist O3 vertretbar und vereinfacht Konsistenz, Backup und Löschung; für den Dauerbetrieb ist O2 wirtschaftlicher.
Die Wahl ist **Entscheidung E16** (Kapitel 9).

**Weitere Festlegungen (gelten für alle Optionen):**

* **Aufbewahrung und Konsistenz:** Belege werden bei Löschung zunächst nur in der DB als gelöscht markiert (wie heute Soft Delete); der physische Löschjob läuft erst nach Ablauf der Aufbewahrungsfrist
  (Vorschlag: konfigurierbar, mindestens so lange wie die Datenbank-PITR-Aufbewahrung, rechtliche Frist mit Steuerberatung klären). Dadurch ist **jeder Datenbankstand im Wiederherstellungsfenster auch dateiseitig vollständig**.
* **Unveränderbarkeit:** Nach der Quittungsausstellung (Changelog UV-65) bleibt der Beleg unverändert; im Objektspeicher zusätzlich Object Lock bzw. Versionierung.
* **Integrität:** SHA-256 beim Upload, Prüfung bei Wiederherstellung und stichprobenartig im Betrieb.
* **Verschlüsselung:** serverseitig (Objektspeicher/Festplatte); optional anwendungsseitig mit zufälligem Dateischlüssel, umhüllt mit dem Mandanten-DEK (ADR-6), dadurch Crypto-Shredding auch für Dateien.
* **Quoten und Metering:** `size_bytes` summiert sich je Mandant (Entitlements, F14).
* **Zugriff:** Auslieferung immer über die API mit Mandanten- und Rollenprüfung (kein Direktlink). Kurzlebige signierte Links erst nach Prüfung und nur, wenn die Last es verlangt.
* **Virenscan-Hook:** `IFileScanner` (Standard: nur Signaturprüfung wie heute `FileSignatureHelper`; Managed: optional ClamAV).
* **Export:** `/receipts/export` streamt aus `IFileStorage`; Mandanten-Paket enthält die Belege samt Manifest.
* **Standalone:** unverändert Dateisystem; neue Metadatenspalten werden von einem Hintergrundjob nachgefüllt (Größe/SHA-256), ohne Ausfall.



### ADR-11: Paketmodell, Hosts und Verwaltungs-App

**Zielbild (Revision 3):** Das Backend ist ein **NuGet-Paket**. Die Tenant-Version nutzt dieses Paket und ergänzt **weitere APIs**; die Verwaltung der Plattform ist eine **eigene Anwendung** mit eigenem Frontend.
Das deckt sich mit ADR-1 und wird hier konkret ausgearbeitet.

**Pakete**

| Paket | Lizenz / Feed | Inhalt | Genutzt von |
|---|---|---|---|
| `UniVerein.Abstractions` | Apache-2.0, nuget.org | Verträge (`ITenantContext`, `IFeatureGate`, `IFileStorage`, `IKeyProvider`, …), Options- und Ereignisklassen | alle |
| `UniVerein.DAL` | Apache-2.0, nuget.org | Entities, `AppDbContext`, **Migrationen**, Mandanten-Paket-Bibliothek, RLS-Skriptgenerator | alle Hosts, Worker |
| `UniVerein.Core` | Apache-2.0, nuget.org | Controller, Services, Hosted Services, Identity, `AddUniVereinCore()`/`UseUniVereinCore()`/`MapUniVereinCore()` | Standalone-Host, TenantHost |
| `UniVerein.Testing` | Apache-2.0, nuget.org | `WebApplicationFactory`-Basis, Fakes, `TenantIsolationContractTests` | Tests in beiden Repos |
| `UniVerein.Cloud.Catalog` | proprietär, privater Feed | Katalog-Modell (EF, Schema `platform`), Rollen-/RLS-Bootstrap, Katalog-Client | TenantHost, PlatformHost |
| `UniVerein.Cloud.Tenancy` | proprietär, privater Feed | **Tenant-seitige Erweiterung:** Resolver, Statusgate, `CloudEditionInfo`, `IKeyProvider`/`IFileStorage`/`IUsageReporter`-Adapter, **Zusatz-APIs unter `/cloud/*`** | TenantHost |
| `UniVerein.Cloud.Platform` | proprietär, privater Feed | Control-Plane-Logik, Plattform-Identity, **Plattform-API unter `/platform/*`**, Provisioning, Backup, Billing, Worker-Jobs | PlatformHost |

**Hosts (deploybar, jeweils nur wenige Zeilen Startcode)**

| Host | Repo | Zusammensetzung | Zugangsdaten | Erreichbar |
|---|---|---|---|---|
| `UniVerein.Api` (Standalone) | offen | `UniVerein.Core` + Standardimplementierungen | eine DB-Rolle (wie heute) | Kunde, wie heute |
| `UniVerein.Cloud.TenantHost` | geschlossen | `UniVerein.Core` + `Cloud.Tenancy` + `Cloud.Catalog` | **nur `app_tenant` und `catalog_reader`** (RLS greift) | `{slug}.app.beispiel.de` |
| `UniVerein.Cloud.PlatformHost` | geschlossen | `Cloud.Platform` + `Cloud.Catalog` + `UniVerein.DAL` (Migrationen, Mandanten-Paket); Worker als Hintergrunddienst oder eigener Prozess | `platform_worker`, `app_migrator`, KMS-, Objektspeicher-, Zahlungsanbieter-Zugang | `admin.beispiel.de`, nur Superuser, ggf. IP-/VPN-Beschränkung |

Skizze des TenantHost-Starts (Konzept, kein Code im Repo):

```
builder.Services
    .AddUniVereinCore(builder.Configuration, o => o.Edition = Edition.Managed)   // offenes Paket
    .AddUniVereinCloudTenancy(builder.Configuration);                             // geschlossenes Paket

app.UseUniVereinCloudTenancy();   // Host => Mandant, Statusgate (vor Authentifizierung)
app.UseUniVereinCore();           // Authentifizierung, Autorisierung, Rate Limit, ...
app.MapUniVereinCore();           // alle Kern-Endpunkte
app.MapUniVereinCloudTenancy();   // zusätzliche Endpunkte unter /cloud/*
```

**„Weitere APIs“ – zwei Arten**

1. **Tenant-seitig (`/cloud/*`, im TenantHost, Mandanten-Token, RLS).** Dinge, die ein Mandanten-Admin im eigenen Verein sieht oder anstößt: `GET /cloud/account` (Plan, Nutzung, Speicher, Link zum Kundenportal des Zahlungsanbieters),
   `POST /cloud/export-requests` (Datenexport beantragen), `GET /cloud/support-access` (Protokoll der Support-Zugriffe), `GET/PUT /cloud/domain` (eigene Domain). Sie werden als `ApplicationPart` des Pakets `Cloud.Tenancy` registriert.
2. **Plattform (`/platform/*`, im PlatformHost, Plattform-Token).** `tenants`, `plans`, `jobs`, `backups`, `restore-requests`, `support-grants`, `audit`, `billing`. Nur Superuser/Support-Rollen, MFA.

**Warum die Plattform ein eigener Host ist (Sicherheitsargument, ändert den „modularen Monolithen“ aus Revision 1):**
Der Rolle `platform_worker` (`BYPASSRLS`), dem KMS und dem Löschwerkzeug dürfen nie im Prozess stehen, der öffentlich Mandanten-Requests bedient. Wird der TenantHost kompromittiert, bleibt der Schaden auf `app_tenant`/RLS begrenzt.
Gemeinsamer Code liegt in **Bibliotheken** (`Cloud.Catalog`), die Hosts werden getrennt gebaut, ausgerollt und skaliert.

**Verwaltungs-App (Frontend)**

* Eigene SPA im geschlossenen Repo (`console/`), spricht ausschließlich mit der Plattform-API des PlatformHost (eigener Hostname, eigene Plattform-Identity, MFA, kein Tenant-Cookie).
* Kein Code aus dem offenen Frontend (höchstens eine UI-Bibliothek, falls später gewünscht). Das **Mandanten-Frontend** bleibt das offene Frontend (Docker-Image aus dem offenen Repo) und bekommt nur Capabilities und Branding (F13 S4/S5).
* Ein **Kundenportal** (Abo, Rechnungen, Zahlungsmittel) wird zunächst vom Zahlungsanbieter gehostet und über `GET /cloud/account` verlinkt; eine eigene Kunden-App erst bei Bedarf (E22).

**Paket- und Versionsregeln**

* **Eine Kernversion für alle Hosts:** zentrale Paketverwaltung (`Directory.Packages.props`) mit genau einer Variable `UniVereinCoreVersion`; die CI bricht ab, wenn Hosts abweichen. Grund: Migrationen stecken in `UniVerein.DAL`;
  PlatformHost/Worker migriert mit derselben Version, die der TenantHost spricht. **Reihenfolge beim Deployment:** erst Migration (PlatformHost/Worker, Expand), dann TenantHost-Instanzen nacheinander (F12).
* **Öffentliche Oberfläche bewusst klein:** Controller und Services werden `internal`, öffentlich sind Verträge, Optionen und Erweiterungsmethoden. `InternalsVisibleTo` nur für Tests. Ein API-Analyzer (`PublicApiAnalyzers`) hält die Oberfläche fest (6.3).
* **Controller aus Paketen:** `AddUniVereinCore` registriert die Assembly ausdrücklich als `ApplicationPart` (keine Abhängigkeit von Auto-Erkennung); `Cloud.Tenancy` macht dasselbe für seine Controller.
* **Keine Rückreferenzen:** Der Kern kennt weder `Cloud.*` noch Konstanten aus Hosts. Heute referenzieren Controller `Program.*` (feste GUIDs im Host); F4 S9 beseitigt das vor der Paketierung (F5).
* **Signierung und Herkunft:** Paket-ID-Präfix `UniVerein.` auf nuget.org reservieren, Pakete signieren, SourceLink und Symbolpakete, SBOM je Release (passt zu den vorhandenen Trivy/Notices-Workflows).
* **Privater Feed:** GitHub Packages (die Workflows `cleanup-packages.yml` zeigen, dass es schon genutzt wird), Gitea-Registry (`.gitea/` existiert) oder Azure Artifacts. Entscheidung E21.
* **Images:** `tenant-host` ohne Postgres-Clientwerkzeuge; `platform-host` mit `pg_dump` für logische Dumps (oder ein eigener Backup-Job-Container). Das Frontend-Image kommt unverändert aus dem offenen Repo.

**Alternative Lesart, die wir bewusst nicht wählen:** Das Cloud-Paket als NuGet-Abhängigkeit des offenen `UniVerein.Api` (der offene Host „lädt“ die Tenant-Erweiterung). Das würde entweder einen Verweis vom offenen auf geschlossenen Code
oder Plug-in-Laden im offenen Host bedeuten (siehe ADR-1). Der Weg über einen eigenen, dünnen TenantHost liefert dasselbe Ergebnis („Kern als Paket + zusätzliche APIs“) ohne diese Kopplung.



---

## 4. Zielarchitektur

### 4.1 Repositories und Projekte

```
Repo "uni-verein" (öffentlich, Apache-2.0)                      ──► veröffentlicht NuGet-Pakete
  backend/
    UniVerein.Abstractions/    NEU  Verträge: ITenantContext, IFeatureGate, IBackupProvider, IFileStorage,
                                    IKeyProvider, ISystemMailSender, ITenantEnumerator, IEntitlementProvider ...
    UniVerein.DAL/             Entities (ITenantEntity), AppDbContext (IdentityUserContext, Mandantenfilter), Migrations, Mandanten-Paket
    UniVerein.Core/            NEU  Controller, Services, Hosted Services, AddUniVereinCore()/UseUniVereinCore()/MapUniVereinCore()
    UniVerein.Testing/         NEU  Test-Basis und Contract-Tests (Paket)
    UniVerein.Api/             Standalone-Host (dünn): Program.cs, Standalone-Defaults (Single-Tenant, PgDump, LocalFile)
    UniVerein.DbMigrator/      unverändert (Altlast), später ggf. entfernen
    UniVerein.Migrations/      NEU  CLI/Bibliothek "migriere diese Verbindung" (für PlatformHost und Standalone)
    UniVerein.IntegrationTests/  + Contract-Tests (Mandantenisolation, Edition-Matrix)
  frontend/                    + Capabilities, Branding, keine Cloud-spezifische Logik (Image bleibt im offenen Repo)

Repo "uni-verein-cloud" (privat)                                ──► konsumiert NUR die Pakete (Directory.Packages.props)
  src/
    UniVerein.Cloud.Catalog/         Paket: Katalog-Modell (EF, Schema `platform`), Rollen-/RLS-Bootstrap, Katalog-Client
    UniVerein.Cloud.Tenancy/         Paket: Resolver, Statusgate, CloudEditionInfo, Adapter (Keys, Storage, Usage), /cloud/*-Controller
    UniVerein.Cloud.Platform/        Paket: Control-Plane-Logik, Plattform-Identity, /platform/*-Controller, Provisioning, Backup, Billing
    UniVerein.Cloud.Adapters.*/      S3-Speicher, KMS/Vault, Mailversand, Zahlungsanbieter
    UniVerein.Cloud.TenantHost/      Host: Kern + Tenancy (nur app_tenant, catalog_reader)
    UniVerein.Cloud.PlatformHost/    Host: Platform + Worker (platform_worker, app_migrator)
  console/                         Verwaltungs-App (SPA, React) gegen die Plattform-API
  infra/                           Kubernetes/Compose, Postgres-Cluster, PgBouncer, Proxy, Monitoring
  tests/                           inkl. Wiederverwendung von UniVerein.Testing
```

Gemeinsamer Code liegt in **Bibliotheken/Paketen**, deployt werden **getrennte Hosts** (ADR-11). Den Worker kann man anfangs im PlatformHost als `BackgroundService` laufen lassen und später als eigenen Prozess abspalten.

### 4.2 Katalog der Erweiterungspunkte

| Vertrag (Kern) | Ersetzt heute | Kern-Default (Standalone) | Managed-Implementierung (geschlossen) |
|---|---|---|---|
| `ITenantContext` (`TenantId`, `Slug`, `Status`, `Edition`) | – (implizit) | `SingleTenantContext` (fester Wert `default`) | aus Katalog per Host |
| `ITenantResolver` (Middleware-Stufe) | – | No-op | Host/Domain → Katalog (Cache, negative Cache) |
| `ITenantDbContextConfigurator` + `ITenantConnectionInitializer` | `AddDbContext` in `Startup.cs` Z. 51–62 | `ConnectionStrings:Default`, kein Initializer | gemeinsame Verbindung mit Rolle `app_tenant`; Initializer setzt `app.tenant_id` (RLS) |
| `ITenantEnumerator` + `ITenantScopeFactory` | Hosted Services mit einem Scope | liefert genau einen Mandanten | alle aktiven Mandanten, mit Parallelitäts-Limit |
| `IEditionInfo` / `IFeatureGate` | `DemoMode`, `[DisabledInDemo]` | `Standalone` (alles an) | `Managed` (Backup/Restore/Versionscheck aus) |
| `IBackupProvider` | `BackupService` (`pg_dump -h db`) | `PgDumpBackupProvider` | nicht registriert (Capability fehlt) |
| `IFileStorage` (+ `IFileScanner`) | `ReceiptService` / `RECEIPT_STORAGE_PATH` | `LocalFileStorage` und `DbFileStorage` | `S3FileStorage` mit Präfix `tenants/{id}/receipts/` (ADR-10) |
| `IKeyProvider` | `CryptoService`-Konfiguration, `JwtService` | `ConfigurationKeyProvider` | Envelope-Schlüssel je Mandant |
| `ISystemMailSender` / `IEmailSender<UserEntity>` | `MailService` | Mandanten-SMTP, falls konfiguriert | Plattform-Versand als Rückfall (Reset, Einladung) |
| `IInitialAdminProvisioner` | `DefaultDataSeeder` (`admin123`) | Standard-Admin mit Passwortwechsel-Pflicht | Einladungslink an den Erstadmin |
| `IEntitlementProvider` | – | unbegrenzt | Plan-Limits (Mitglieder, Speicher, Features) |
| `IClientIpResolver` | `HttpContextExtensions` | wie heute | + `X-Forwarded-Host`-Regeln |
| `IRateLimitKeyProvider` | IP-Partition in `Startup.cs` | IP | `tenant:ip` |
| `ISecurityEventSink` | `AuditService` | DB-Audit | + Strom ins Plattform-Audit |
| `IUsageReporter` | – | No-op | Metering (Mitglieder, Speicher, Mails) |
| `ITenantMigrationRunner` | `Database.Migrate()` beim Start | Migrate beim Start | ein Worker-Lauf, danach RLS-Skript; Start migriert nicht |
| `ITenantDataPackager` (Mandanten-Paket) | – | Bibliothek im Kern, ohne Endpunkte | Export/Import/Löschen/Verschieben durch Worker mit Rolle `platform_worker` |
| `ITenantRlsScriptProvider` | – | liefert SQL für Policies aus dem EF-Modell | wird nach jeder Migration angewendet, Start-Prüfung |

### 4.3 Anfragepfad im Managed-Modus

```
Browser ──TLS (Wildcard/On-Demand)──► Proxy ──► Cloud.TenantHost
  1. ForwardedHeaders        (Host, Proto, Client-IP nur von bekannten Proxys)
  2. TenantResolution        Host → Katalog-Cache → ITenantContext   (unbekannt: 404 ohne Details)
  3. TenantStatusGate        Suspended → 403/402-Seite, PendingDeletion → 410, Provisioning → 503
  4. RateLimiter             Partition "tenantId:ip"
  5. Authentication (JWT)    Claim tid == ITenantContext.TenantId, SecurityStamp-Prüfung gegen Users (Mandantenfilter)
  6. Authorization           Rollen + Capabilities (IFeatureGate) + Entitlements
  7. Controller/Service      AppDbContext (scoped) trägt CurrentTenantId; Verbindung setzt app.tenant_id (RLS)
  8. Logging                 Serilog-Enricher "TenantId" (keine Mandantendaten in Meldungen)
```

### 4.4 Control-Plane-Datenmodell (geschlossen, Schema `platform` im selben Cluster)

Der Katalog liegt in **derselben Datenbank, Schema `platform`**, mit eigenen Rollen (`catalog_reader` nur lesend für den Resolver, `platform_worker` für Änderungen). Die Rolle `app_tenant` hat darauf keinen Zugriff.
Die Katalog-ID `platform.tenants.id` ist der Wert von `tenant_id` in allen Datentabellen. Ein Fremdschlüssel dorthin ist aus dem Kern nicht möglich (der Kern kennt den Katalog nicht);
stattdessen prüft ein täglicher Konsistenzjob, dass jede `tenant_id` der Datentabellen im Katalog existiert (und meldet Waisen).

| Tabelle | Inhalt |
|---|---|
| `Tenants` | `Id`, `Slug` (unique, reservierte Slugs), `DisplayName`, `Status` (Pending, Provisioning, Active, Suspended, PendingDeletion, Deleted, Failed), `PlanId`, `CreatedAt`, `SuspendedAt`, `DeletionScheduledAt`, `Shard` (Standard `main`) |
| `TenantDomains` | `TenantId`, `Hostname`, `Kind` (Subdomain/Custom), `VerifiedAt`, `CertificateState` |
| `TenantKeys` | `TenantId`, `WrappedDek`, `KekId`, `Version`, `RotatedAt` |
| `TenantStorage` | `TenantId`, `StorageKind` (db/s3), `Bucket/Präfix`, `UsedBytes`, `QuotaBytes` |
| `Plans`, `PlanEntitlements`, `TenantEntitlementOverrides` | Limits/Features |
| `Subscriptions`, `BillingEvents` | Zahlungsanbieter-Sync |
| `PlatformUsers` (Identity) | Superuser, Support, nur Lesen, Billing; MFA Pflicht |
| `SupportAccessGrants` | wer, welcher Mandant, Grund, Ticket, gültig bis, Freigeber |
| `ProvisioningJobs`, `JobSteps` | Zustandsautomat, Wiederaufnahme, Fehler |
| `BackupRuns`, `RestoreRequests`, `TenantPackages` | Cluster-/Dump-Läufe, Mandanten-Pakete (Export/Import), Prüfsummen, Aufbewahrung, Freigaben |
| `DeletionRequests`, `ExportRequests` | Löschkarenz, Datenexport |
| `PlatformAuditLog` | unveränderlich (append-only), getrennt vom Mandanten-Audit |
| `UsageSnapshots` | Mitglieder, Speicher, Mails je Tag |

### 4.5 Mandanten-Lebenszyklus

```
 Pending ─► Provisioning ─► Active ◄──► Suspended
                │              │            │
                ▼              ▼            ▼
              Failed      PendingDeletion ──(Karenz, z. B. 30 Tage)──► Deleted
                              (Export möglich)          (Zeilen löschen + Belege nach Frist + DEK vernichten)
```

Provisioning ist ein **idempotenter, wiederaufnehmbarer** Ablauf: Slug reservieren ▸ Katalogeintrag ▸ Mandantenschlüssel erzeugen ▸ Referenzdaten im Mandantenkontext
(Rolle `platform_worker` setzt `app.tenant_id`) ▸ Erstadmin per Einladung ▸ Speicher/Quote ▸ Status `Active` ▸ Willkommensmail. Es wird **keine Datenbank und keine DB-Rolle** angelegt, was den Ablauf gegenüber
„Datenbank pro Mandant“ stark vereinfacht. Jeder Schritt ist protokolliert und wiederholbar; Abbruch vor `Active` löscht alle Zeilen mit dieser `tenant_id` (gleiches Werkzeug wie die Löschung).

---

## 5. Migrationspfad: Features F0 bis F18

**Arbeitsweise (nach vereinbartem Workflow):** Jedes Feature ist ein Ticket mit **einem Branch** (z. B. `UV-xx-Identity`) und
mehreren logischen Commits (**Stufen** S1, S2, …). Commit-Nachrichten beginnen mit dem Ticketschlüssel (`UV-xx: …`).
Es gibt keine Pull Requests je Stufe. Jede Stufe hält die Testsuite grün, hat einen Eintrag unter `[Unreleased]` im
`CHANGELOG.md` (Bruchstellen **fett**), und ist für Standalone-Updates rückwärts abgesichert. Neue C#-Typen: **ein Typ pro
Datei, Klassen statt Records**. Ticketnummern `UV-xx` sind Platzhalter.

**Empfohlene Reihenfolge (Revision 4): Identity und `tenant_id` zuerst.** F4 wird in zwei Teile geschnitten:

* **F4a** = F4 S1 bis S3: Verträge (`ITenantContext`, `ITenantEntity`), Klassifikation aller Entities, Expand-Migration mit `tenant_id` (konstanter Standardmandant) und erweiterten Indizes. Dazu minimal in `SaveChangesAsync`: neue Zeilen bekommen `TenantId` des Standardmandanten. **Noch keine** Filter und kein Wächter, das Verhalten ändert sich nicht.
* **F4b** = F4 S4 bis S11: Filter, Schreibwächter, `FindAsync`-Bereinigung, Hintergrunddienste, Seeds/GUIDs, öffentliche Endpunkte, Belege.

Warum so: Die Benutzertabelle wird dann nur **einmal** angefasst. Identity legt Benutzername und E-Mail gleich mit `(tenant_id, normalized_…)` als Unique-Index an, statt ihn später umzubauen. Die zwei riskantesten Schemaänderungen
(Identity, `tenant_id`) kommen früh, solange es nur Standalone-Installationen gibt und der Rest des Umbaus noch nicht darauf aufbaut. Sie gehen als **getrennte Releases** raus, damit Bestandsnutzer immer nur eine Änderung auf einmal erleben.

Identity braucht von F1/F2 nur wenig: Die Anmeldung und `UsersController` (F3 S1 bis S7) hängen an nichts davon. **F3 S8** (Passwort-Reset, Einladung, Startpasswort-Pflicht) braucht `ISystemMailSender` und den
`IInitialAdminProvisioner` aus F2 (S4, S5) und kommt deshalb nach F2.

```
F0 ─► F4a ─► F3 (S1–S7) ─┬─► F1 ─► F2 ─► F3 (S8) ─► F4b ─► F5 ─► F6 ─┬─► F7 ─► F8 ─┬─► F9
      (tenant_id)        │                                          │             ├─► F10 ─► F11
      (Identity)         │                                          │             └─► F12
                         │  (Silo-Zwischenschritt nach F3 S8)       └──────────────► F13 ─► F14 ─► F15 ─► F17 ─► F18
 F16 (Recht/Compliance) läuft ab F0 parallel bis F18
```

Voraussetzung für alles: **F0** (EF-Core-10-Upgrade und Charakterisierungstests für die Anmeldung, S1 und S4). Ohne dieses Sicherheitsnetz ist Identity als Erstes riskanter, nicht billiger.

---

### F0: Vorbereitung, Inventar, Absicherung

**Ziel.** Sicherheitsnetz und Klarheit, bevor Struktur geändert wird.

**Stufen**

* **S1 Charakterisierungstests.** Die 68 Testdateien auf Lücken prüfen (Auth, Backup, Seeding, öffentliche Endpunkte,
  Hintergrunddienste). Fehlende „Golden-Master“-Tests ergänzen: Login-Flows (mit/ohne 2FA, Lockout, Cookie vs. Bearer, CSRF),
  Rollenmatrix je Endpunkt, Backup-Roundtrip (SQLite-Variante existiert als `SqliteBackupService`), Seeder-Ergebnis.
* **S2 Inventar abschließen** (Lücken aus 1.7): alle 31 Controller → Rolle/Anonymität-Tabelle; alle `IConfiguration`-Zugriffe;
  alle `static`/Singleton-Zustände; alle Stellen mit `IgnoreQueryFilters()`; alle Stellen mit Raw SQL; alle `Find`/`FindAsync`-Aufrufe; alle Dateizugriffe; Klassifikation aller Entities (mandantenbezogen oder global).
  Ergebnis als Anhang 10.1 aktualisieren.
* **S3 Hygiene.** Kleinigkeiten, die später stören: `ContributionService` ist in `Startup.cs` doppelt registriert (Z. 69 und 73);
  `redme.md`-Tippfehler; Typ-/Dateikonventionen prüfen.
* **S4 Plattform-Upgrade.** EF Core 9 → 10 und Npgsql 9 → 10 (**zwingende Voraussetzung** für Identity 10 und für die benannten Query Filter der gemeinsamen Datenbank, F4);
  SQLite-Provider mitziehen; Migrationen unverändert; Integrationstests grün.
* **S5 Architektur-Dokumente.** Diese Konzeptdatei in `docs/` einchecken, ADRs als einzelne kurze Dateien, `CONTRIBUTING.md`
  um den Open-Core-Abschnitt (2.5) ergänzen.
* **S6 Entscheidungen** (Kapitel 9) mit Entscheidungsdatum festhalten, CLA/DCO-Entscheidung und Marke anstoßen.

**Abnahme.** Testsuite grün auf EF 10; Inventartabellen vollständig; Entscheidungsliste beantwortet.
**Risiko.** EF-10-Verhaltensänderungen bei Migrationen oder SQLite-Konvertern (siehe `AppDbContext` Zeilen 343–369).
**Rückfall.** Upgrade getrennt revertierbar (eigener Commit).

---

### F1: Edition und Capabilities (Feature-Gates)

**Ziel.** Betriebsmodus als sauberes Konzept; Backup ist abschaltbar, ohne den Kern zu verzweigen.

**Stufen**

* **S1 Verträge.** `IEditionInfo`, `IFeatureGate`, Enum `Feature`, Attribut `RequiresFeature`. Klassen, keine Records,
  je Datei ein Typ.
* **S2 Demo migrieren.** `DemoMode`/`DisabledInDemoAttribute` auf Capabilities abbilden (Edition `Demo`). Verhalten unverändert
  (403 `DEMO_MODE_DISABLED` bleibt), Tests angepasst.
* **S3 Konfiguration.** `Edition` per Konfiguration (`Edition=Standalone` als Default). Der Managed-Host setzt die Edition im Code
  (`AddUniVereinCore(o => o.Edition = Edition.Managed)`) und nicht über eine Umgebungsvariable, damit sie sich im Betrieb nicht versehentlich ändert.
* **S4 Endpunkt-Mapping.** Application-Model-Convention: Controller/Aktionen mit nicht verfügbarer Capability werden
  **nicht gemappt** (404 statt 403). Backup-Capability als erster Anwendungsfall.
* **S5 Frontend.** `GET /web-page-config` liefert `capabilities` (zusätzlich zu `demo`). Menüeinträge und die Seite `Backup.tsx`
  richten sich danach. E2E-Tests (Playwright) für „Backup sichtbar/unsichtbar“.
* **S6 Versionscheck.** `FirmwareCheckBackgroundService` und `NotificationController`-Versionslogik hinter Capability `VersionCheck`.

**Abnahme.** Test: Edition `Managed` ⇒ `/backup*` liefert 404, Backup-Menü fehlt; Standalone unverändert.
**Standalone-Wirkung.** Keine sichtbare Änderung.

---

### F2: Infrastruktur-Abstraktionen im Kern

**Ziel.** Alles, was heute „global/Datei/Config“ ist, hinter Interfaces ziehen. **Noch kein Mandantenbezug**, reines Refactoring.

**Stufen**

* **S1 `IFileStorage` (ADR-10).** Zusätzlich Expand-Migration `ReceiptFiles` um `size_bytes`, `sha256`, `storage_kind`, `storage_key`, `uploaded_at` (nullable, Nachfüll-Job für Altbestand), Waisen-Prüfung als Hintergrunddienst (zunächst nur Warnung). `ReceiptService` (Speichern, Lesen, Löschen, ZIP-Export) nutzt die Abstraktion; `LocalFileStorage`
  verhält sich byte-identisch (`RECEIPT_STORAGE_PATH`, flache GUID-Dateien). Streaming-Schnittstellen, keine Pfade nach außen.
  `BackupService` und `ReceiptsController` (Export) greifen nicht mehr auf Pfade zu.
* **S2 `IBackupProvider`.** `BackupService` wird `PgDumpBackupProvider`; **Host/Benutzer/Datenbank/Passwort aus der Verbindungszeichenfolge
  ableiten** statt fest `-h db`. Die vier `ConnectionStrings:*`-Schlüssel bleiben als Rückfall.
* **S3 `IKeyProvider`.** `CryptoService`, `JwtService`, `TwoFactorService` (nutzt `Jwt:Key` für Challenges) beziehen Schlüssel
  über den Provider. Default liest wie heute. Prüfen, dass `TwoFactorService` die Challenge-Signatur nicht mit dem Sitzungsschlüssel
  vermischt (eigener abgeleiteter Schlüssel, HKDF, wäre eine Verbesserung).
* **S4 `ISystemMailSender`.** Gemeinsame Schnittstelle für Systemmails (Selbstanmeldung, Kalender, Belege, künftig Reset/Einladung);
  `MailService` bleibt die Standard-Implementierung auf Basis der `MailSettings`.
* **S5 Seeder aufteilen.** `DefaultDataSeeder` → `IReferenceDataSeeder` (Kategorien, Beitragsplan) und
  `IInitialAdminProvisioner` (Standalone: `Admin` mit zufälligem oder gewähltem Startpasswort).
* **S6 Startmigration.** `Program.cs`: `Database.Migrate()` hinter `ITenantMigrationRunner` mit Schalter
  `Database:AutoMigrate` (Default `true`).

**Abnahme.** Alle Tests grün; ZIP-Backup-Roundtrip identisch; keine direkten `File.*`-Zugriffe auf Belege außerhalb von `LocalFileStorage`.
**Standalone-Wirkung.** Keine; ein Pfad wird robuster (kein fester Host `db`).
**Risiko.** Streaming großer Backups; Verhalten bei `FileMode`/Rechten im Container (`cap_drop: ALL`, Volume `./receipts`).

---

### F3: ASP.NET Core Identity im Kern

**Ziel.** Alle Benutzer laufen über Identity, **ohne** Bruch für Bestandsinstallationen. Das ist das größte Einzelrisiko im Kern,
deshalb in kleinen, rückfallfähigen Stufen. Nach F3 ist ein Silo-Betrieb (Variante A) möglich.

**Stufen**

* **S1 Interface für Nachverfolgung.** `ITrackedEntity` (`Id`, `CreatedAt`, `DeletedAt`), `BaseEntity` implementiert es,
  `SaveChangesAsync` prüft das Interface. Rein technisch, keine Schemaänderung.
* **S2 Hasher.** `Argon2IdentityPasswordHasher` (`IPasswordHasher<UserEntity>`): liest Altformat und neues versioniertes Format,
  meldet `SuccessRehashNeeded`. Unit-Tests mit Vektoren aus dem Altcode (`CryptoService.HashPassword`-Ausgaben als Fixtures).
  Parallelitätslimit für Hashing.
* **S3 Schema (additiv).** `UserEntity : IdentityUser<Guid>, ITrackedEntity`. Spaltenabbildung auf die **bestehenden Namen**
  (`username`, `email`, `password_hash`, `role`, `totp_secret`, …) plus neue Identity-Spalten: `normalized_user_name`,
  `normalized_email`, `security_stamp`, `concurrency_stamp`, `email_confirmed`, `lockout_*`, `access_failed_count`,
  `two_factor_enabled`, `phone_*` (ungenutzt). `AppDbContext : IdentityUserContext<UserEntity, Guid>`; Tabellen für Claims/Logins/Tokens
  entstehen (leer). **Expand-Migration:** neue Spalten nullable/Default, Backfill von `normalized_user_name`, `normalized_email` (HMAC),
  `security_stamp` (= zufällig je Benutzer). Vorab-Check auf Duplikate nach Normalisierung, Abbruch mit klarer Meldung statt stiller Korruption. Liegt F4a davor (empfohlen), werden die Unique-Indizes direkt als `(tenant_id, normalized_user_name)` und `(tenant_id, normalized_email)` angelegt.
* **S4 Stores & Normalizer.** `ILookupNormalizer` (E-Mail-HMAC), `IUserClaimsPrincipalFactory` (Rolle, Name, Stamp),
  `IUserAuthenticatorKeyStore` auf `totp_secret` (verschlüsselt), `IUserTwoFactorRecoveryCodeStore` auf `UserRecoveryCodes` (gehasht),
  `IUserTwoFactorTokenProvider` mit Replay-Schutz.
* **S5 Login auf `SignInManager` umstellen.** `AuthController`: `CheckPasswordSignInAsync(lockoutOnFailure: false)`; Timing-Angleich
  für unbekannte Benutzer bleibt; vorhandene `LoginAttemptTracker`/`AccountLockoutTracker` bleiben; 2FA-Challenge bleibt. Response-Formate
  (`LoginApiResult`, `LoginTwoFactorRequiredApiResult`, `LoginApiBlockedResult`) **unverändert**.
* **S6 SecurityStamp statt `SessionVersion`.** `JwtService` schreibt Stamp-Claim, `OnTokenValidated` vergleicht. Logout/Passwort/2FA
  rufen `UpdateSecurityStampAsync`. **Alle Sitzungen werden einmal ungültig** (Changelog-Hinweis).
* **S7 `UsersController` auf `UserManager`.** Anlegen, Ändern, Passwort, Löschen (Soft Delete), 2FA-Reset über Manager; Audit-Einträge bleiben;
  Passwortrichtlinie über `PasswordOptions` (min 10, max 128). Regel „letzten Admin nicht entfernen“ prüfen/ergänzen.
* **S8 Neue Flows.** Passwort-Reset und Einladung per Token (`IEmailSender<UserEntity>` → `ISystemMailSender`), E-Mail-Bestätigung (optional),
  „Passwort muss geändert werden“ (`MustChangePassword`) für den Standard-Admin. Data-Protection-Schlüssel persistieren (siehe ADR-3);
  Compose-Dateien um das Volume bzw. Datenbanktabelle ergänzen. Frontend: Seiten „Passwort vergessen“, „Einladung annehmen“.
* **S9 (optional) Rollen als Identity-Rollen.** `AspNetRoles` mit festen IDs für `ADMIN`, `USER`, `FINANCIAL_MANAGER`, Mehrfachrollen
  möglich. Nur angehen, wenn ein Bedarf entsteht (z. B. Vorstand + Kassenwart). Sonst bleibt die Spalte.
* **S10 Aufräumen (frühestens zwei Releases später).** Alte Spalten (`session_version`, `failed_attempts`, `blocking_login_timeout`,
  `last_failed_login_attempt`, `totp_enabled`/`two_factor_enabled` Dopplung) entfernen (Contract-Migration), alten Hash-Code nur
  noch als Lese-Kompatibilität behalten, bis alle Hashes migriert sind (Auswertung: Anzahl Hashes im Altformat; Benutzer, die nie mehr
  einloggen, behalten Altformat, der Verify-Pfad bleibt deshalb dauerhaft).

**Abnahme.** Alle bestehenden Auth-Tests laufen ohne Änderung der HTTP-Verträge; Testfälle für Rehash beim Login, 2FA-Replay,
Recovery-Code, Passwort-Reset, Sitzungswiderruf; Migrationstest auf einer Kopie realistischer Daten (inkl. verschlüsselter E-Mails).
**Standalone-Wirkung.** Einmaliges Neuanmelden; neue Flows verfügbar; `docker-compose*` mit Data-Protection-Ablage.
**Risiken.** (1) Doppelte Benutzernamen nach Normalisierung. (2) Identity-Defaults überschreiben unsere Sicherheitsentscheidungen
(Lockout!). (3) `UserEntity` wird in vielen Services referenziert (`Receipt.User`, Kalender, Audit): Kompilierfehler sind erwünscht, Migrationsrisiko gering,
da PK/Tabelle gleich bleiben. (4) Timing-Seitenkanal beim neuen Hasher.
**Rückfall.** Expand-Migration lässt Altspalten bestehen; Rückbau durch Revert der Commits S5 bis S8 ohne Datenverlust möglich, solange S10 nicht ausgeführt wurde.

> **Optionaler Zwischenschritt „Silo-Betrieb“ (nach F3).** Ein Skript im privaten Repo startet pro Kunde ein Compose-/Kubernetes-Set aus dem
> **unveränderten Standalone-Image** (Edition `Managed` ist hier nicht nötig; Backup bleibt aktiv und der *Betreiber* sichert extern). Erste Kunden,
> Feedback, Abrechnung manuell. Kosten: ca. 150 bis 300 MB RAM je App-Instanz plus Datenbank; Updates je Kunde. Der Zwischenschritt ist nur sinnvoll,
> wenn Kunden vor F13 gewonnen werden sollen, und widerspricht der Vorgabe „eine Datenbank“ nur vorübergehend: Silo-Kunden werden mit F17 in die gemeinsame Datenbank überführt.

---

### F4: Mandantenfähiges Schema im Kern (`tenant_id`, Filter, Wächter)

**Ziel.** Der Kern kennt „aktueller Mandant“ und trennt Daten in **einer** Datenbank. In Standalone gibt es genau einen Standardmandanten; Verhalten und HTTP-Verträge ändern sich nicht.
Das ist mit der gemeinsamen Datenbank der größte Block des Kern-Umbaus. **F4 wird in F4a (S1 bis S3) und F4b (S4 bis S11) geschnitten; F4a läuft vor F3** (siehe Reihenfolge am Anfang von Kapitel 5).

**Stufen**

* **S1 Verträge.** In `UniVerein.Abstractions`: `ITenantContext`, `ITenantResolver`, `ITenantEntity`, Attribut `GlobalEntity`, `TenantDefaults.DefaultTenantId`, `ITenantEnumerator`, `ITenantScopeFactory`,
  `ITenantConnectionInitializer`, `IRateLimitKeyProvider`. Standard-Implementierungen `SingleTenantContext` usw. Ein Typ pro Datei, Klassen statt Records.
* **S2 Klassifikation.** Jede der ca. 32 Entities wird mandantenbezogen (`ITenantEntity`) oder `[GlobalEntity]`. Voraussichtlich **global**: nur `FirmwareVersionEntity` (und nur relevant in Standalone).
  `FirmwareVersionNotificationEntity` hängt an Benutzern, ist also mandantenbezogen. Reflection-Test: keine Entity ohne Klassifikation; neue Entities lassen den Build rot werden.
* **S3 Schema-Migration (Expand).** Pro mandantenbezogener Tabelle `tenant_id uuid` zunächst mit konstantem `DEFAULT` (PostgreSQL ≥ 11 macht das ohne Tabellenumschreibung) auf den Standardmandanten. Danach:
  Unique-Indizes erweitern (`BookingNumbers (tenant_id, year, kind, sequence)`, `PaymentAcknowledgements (tenant_id, year, sequence)`, Identity-Benutzername/E-Mail), Singleton-Tabellen
  (`CreditorConfigs`, `WebPageConfigs`, `MailSettings`, `CalendarSettings`) erhalten partielle Unique-Indizes `(tenant_id) WHERE deleted_at IS NULL`, führende Indizes `(tenant_id, …)` für die häufigen Abfragen
  (Mitglieder, Beiträge, Belege, Einnahmen, Audit-Log, Benachrichtigungen, Kalender). Bei großen Tabellen `CREATE INDEX CONCURRENTLY` (EF: `suppressTransaction: true`).
  SQLite-Variante der Migration getrennt prüfen (andere DDL-Fähigkeiten, Konverter in `AppDbContext` Z. 343–369).
* **S4 `AppDbContext`.** Konstruktor erhält `ITenantContext`; Eigenschaft `CurrentTenantId`; eine **Modell-Konvention** setzt je mandantenbezogener Entity die benannten Filter `Tenant` und `SoftDelete`
  (die bisherigen Einzel-`HasQueryFilter`-Aufrufe entfallen, in EF 9 hätten sie sich gegenseitig überschrieben). `SaveChangesAsync`: stempelt `TenantId` bei `Added`, wirft bei fremder oder geänderter `TenantId`.
  Der `DEFAULT` aus S3 wird entfernt, damit vergessenes Stempeln sofort auffällt. `UniVerein.DbMigrator` (Altwerkzeug) bekommt den Standardmandanten.
* **S5 Zugriffsstellen bereinigen.** Die 13 Aufrufe `IgnoreQueryFilters()` werden `IgnoreQueryFilters(["SoftDelete"])`. **Alle `Find`/`FindAsync` werden durch `FirstOrDefaultAsync(x => x.Id == id)` ersetzt**
  (siehe 1.4). `ExecuteUpdate/ExecuteDelete` (z. B. Logout in `AuthController`) sind gefiltert, aber prüfen; Raw SQL nur über Allowlist. Der Analyzer `BannedApiAnalyzers` verbietet `Find`, `FindAsync`,
  `IgnoreQueryFilters()` ohne Namen und `ExecuteSqlRaw*` ohne Ausnahme (Datei `BannedSymbols.txt`). Test: Datensatz-GUID eines anderen Mandanten über jeden Endpunkt ⇒ 404.
* **S6 Hintergrunddienste.** Jeder Dienst iteriert `ITenantEnumerator` und öffnet je Mandant einen Scope über `ITenantScopeFactory` (setzt `ITenantContext` **vor** der Nutzung des DbContext). Ausnahmen eines Mandanten
  dürfen andere nicht blockieren, Parallelitätslimit konfigurierbar. Betrifft `ContributionBackgroundService`, `PendingSelfEnrollmentCleanupService`, `CalendarReminderBackgroundService`,
  `CalendarMailBackgroundService`, `FirmwareCheckBackgroundService` (Capability), `DemoResetBackgroundService`.
* **S7 In-Memory-Zustand.** `LoginAttemptTracker`/`AccountLockoutTracker`: Schlüssel um `TenantId` erweitern. `CalendarMailQueue`: `CalendarMailJob` bekommt `TenantId`, Verbraucher öffnet den passenden Scope,
  Limits (30 Jobs je Akteur und Stunde) je Mandant. Optional austauschbarer Speicher (`ILoginAttemptStore`) für mehrere Instanzen.
* **S8 SignalR, Logging, Rate Limit.** `EmailProgressHub`: `TenantId` an der Verbindung merken, `MailService` prüft vor `Clients.Client(connectionId)`. Serilog-Enricher `TenantId`. `IRateLimitKeyProvider`
  (Standard IP) und globales Parallelitätslimit für Argon2-Hashing.
* **S9 Seeds und feste GUIDs.** `MembersController`, `MailController`: „Alle“-Kategorie über `Category == "ALL"` statt `Program.MemberCategoriesAll`. `ImportController`: Standardplan und „Student“ ebenso über Schlüssel
  (neue Spalte bzw. `IsDefault` am Beitragsplan, Backfill für Bestand). `DefaultDataSeeder` → `IReferenceDataSeeder` je Mandant mit **neu erzeugten GUIDs**; der Admin wird über Rolle/Namen statt `AdminUserId` gefunden.
  Bestehende Standalone-Zeilen behalten ihre GUIDs (Lookup nach Schlüssel). `DemoDataService` und `frontend/e2e/BackendClient.ts` anpassen.
* **S10 Öffentliche Endpunkte.** Selbstanmeldung, öffentlicher Kalender, Kalender-Feed und `web-page-config` lesen ausschließlich im aufgelösten Mandanten; ohne Mandant antworten sie 404. Der Feed-Token wird
  zusätzlich an den Mandanten des Hosts gebunden.
* **S11 Belege.** `ReceiptFiles` bekommt `tenant_id` (S3); `IFileStorage` adressiert `(TenantId, FileId)`. `LocalFileStorage` bleibt in Standalone flach, in Managed gilt das Präfix der Implementierung.

**Abnahme.** Standalone-Testsuite unverändert grün. Neue Tests mit **zwei Mandanten in einer SQLite-Datei**: kein Endpunkt liefert Fremddaten; Hintergrunddienste bedienen beide; Tracker, Mail-Queue und Hub vermischen nichts;
Buchungsnummern zweier Mandanten laufen unabhängig lückenlos. Pläne der häufigsten Abfragen auf PostgreSQL mit `EXPLAIN` geprüft (Index `tenant_id` wird genutzt).
**Standalone-Wirkung.** Eine umfangreiche, aber additive Migration; Tabellen bekommen `tenant_id`. Update-Weg (`docker-compose-update.yml`) und große Bestände testen.
**Risiken.** Umfang (ca. 30 Entities, ca. 30 Controller); vergessene `Find`-/Raw-SQL-Stellen; Performance durch zusätzliche Filter; Abfragen mit `Include` über mehrere Filter; Migration auf großen Tabellen.
**Rückfall.** Expand-Migration lässt sich revertieren, solange S4 (Wächter) nicht live war; danach Forward-Fix.

---

### F5: Kernbibliothek extrahieren (Hosting-API)

**Ziel.** Ein zweiter Host kann den Kern einbinden. Standalone-Host bleibt dünn.

**Stufen**

* **S1 Projekt `UniVerein.Core`.** Controller, Services, Hosted Services, Extensions, Validators, Security aus `UniVerein.Api` in die Bibliothek
  (Namensräume zunächst beibehalten, um den Diff klein zu halten); `UniVerein.Api` referenziert sie. **Voraussetzung:** Keine Klasse im Kern darf `Program.*` (Host-Konstanten) verwenden; das erledigt F4 S9.
* **S2 Eintrittspunkte.** `AddUniVereinCore(IConfiguration, Action<UniVereinOptions>)`, `UseUniVereinCore()`, `MapUniVereinCore()`; `Startup.cs` und
  `Program.cs` bauen darauf auf. Controller als `ApplicationPart` registrieren. Optionsklasse enthält u. a. Edition, Ablageorte, Feature-Schalter.
* **S3 Reihenfolge der Middleware vertraglich festlegen**, inklusive Platz für `UseTenantResolution()` vor Auth (Erweiterungsslots als Callbacks:
  `options.BeforeAuthentication`, `options.ConfigureAuthentication`).
* **S4 Ersetzbare Registrierungen.** Alle Kernregistrierungen mit `TryAdd…`, damit ein Host Implementierungen **vor oder nach** `AddUniVereinCore` überschreiben kann;
  Test, der die Auflösung aller Verträge prüft.
* **S5 Contract-Tests-Paket.** `UniVerein.Testing` mit `WebApplicationFactory`-Basis, Fake-Zeit, Fake-Mail, Testdaten und einer abstrakten Testsammlung
  `TenantIsolationContractTests` (siehe F6). Das geschlossene Repo erbt davon.
* **S6 Pakete (ADR-8, ADR-11).** `UniVerein.Abstractions`, `UniVerein.DAL`, `UniVerein.Core`, `UniVerein.Testing` als NuGet-Pakete: SemVer, Vorabversionen auf nuget.org, Paket-ID-Präfix reservieren, Signierung, SourceLink/Symbole, SBOM,
  `PublicApiAnalyzers`, **Sichtbarkeit minimieren** (Controller/Services `internal`, nur Verträge und Erweiterungsmethoden öffentlich; `InternalsVisibleTo` nur für Tests), Schalter `UseLocalCore` für die lokale Entwicklung.
  Änderungs-Policy (Abschnitt 6.3). Docker-Build des Standalone-Images bleibt identisch; `UniVerein.Api` bezieht den Kern zunächst per Projektreferenz, der Beispielhost in den Tests aber über das **gepackte** Paket.
* **S7 Dokumentation.** „Extension Guide“ für Entwickler (öffentlich, Beispiel-Host mit alternativer `IFileStorage`-Implementierung).

**Abnahme.** Ein Minimal-Beispielhost (nur in den Tests, bezieht die Pakete aus einem lokalen Feed statt per Projektreferenz) startet den Kern mit eigener `IFileStorage` und einem zusätzlichen eigenen Controller; Image-Größe und Startzeit des Standalone-Containers unverändert.
**Risiko.** Großes mechanisches Verschieben ⇒ Merge-Konflikte mit parallelen Features. Deshalb: F5 in einem Zug auf frisch aktualisiertem `main`, keine parallelen Feature-Branches.

---

### F6: Mehrmandanten-Sicherheit im Kern (Isolation nachweisbar machen)

**Ziel.** Die Isolationsgarantien einer **gemeinsamen** Datenbank werden im offenen Kern **testbar** und durch Postgres selbst abgesichert, bevor es einen echten geschlossenen Teil gibt.

**Stufen**

* **S1 Tenant-Claim.** `JwtService` schreibt `tid` (Standalone: Standardmandant); die Token-Prüfung vergleicht `tid` mit `ITenantContext`. Token eines anderen Mandanten ⇒ 401, auch mit gültiger Signatur.
* **S2 Schlüsselbindung.** Signierschlüssel je Mandant über `IKeyProvider`; Audience = Mandantenkennung.
* **S3 Cookies.** Kein `Domain`-Attribut (Test), optional Cookie-Name mit Mandantenkürzel für die Entwicklung unter `localhost`.
* **S4 Links.** Selbstanmeldung, Kalender-Feed und E-Mail-Links nutzen `PublicBaseUrl` **oder** den aufgelösten Host. Managed: immer Host aus dem Mandantenkontext (kein freies Feld, Host-Header-/Phishing-Risiko).
* **S5 RLS-Unterstützung im Kern.** `TenantRlsConnectionInterceptor` (setzt `app.tenant_id` beim Öffnen, setzt zurück beim Schließen; Verhalten mit dem Npgsql-Pool und gegebenenfalls PgBouncer im Transaktionsmodus
  mit `set_config(..., true)` prüfen), Option `Tenancy:RowLevelSecurity`, `TenantRlsScriptGenerator` (Policy je Tabelle aus dem EF-Modell, `ENABLE` + `FORCE ROW LEVEL SECURITY`, Rollenrechte), Prüfmethode „fehlt irgendwo eine Policy?“.
* **S6 Isolationstests.** Abstrakte Sammlung `TenantIsolationContractTests` mit Mandant A und B in **einer** Datenbank: für **jeden** Endpunkt (aus Endpoint-Metadaten erzeugt) ist A mit B-Token unlesbar; fremde IDs in Pfad/Body ⇒ 404/403; Audit-Log und
  Hub getrennt; Belege nicht abrufbar. Auf PostgreSQL zusätzlich ein **RLS-Test**: absichtlich ohne EF-Filter abfragen (Test-Hilfsmittel) ⇒ Rolle `app_tenant` sieht trotzdem nur die eigenen Zeilen; ohne `app.tenant_id` ⇒ 0 Zeilen.
  Architekturtests (NetArchTest): kein `new AppDbContext`, kein statischer veränderlicher Mandantenzustand, `ITenantContext` nur über Scope-Dienste.
* **S7 Nebenläufigkeit.** Parallele Buchungsnummern- und Quittungsvergabe (`BookingNumberService`, `MaxNumberingAttempts = 3`): zwei Mandanten gleichzeitig (keine Kollision) und ein Mandant mit vielen parallelen Zahlungen (Wiederholungen reichen,
  keine Lücke, kein Duplikat). Bei Bedarf Wiederholungsanzahl erhöhen oder per Datenbank-Sequenz je `(tenant, year, kind)` ersetzen.
* **S8 Härtung (optional, empfohlen).** Zusammengesetzte Fremdschlüssel `(tenant_id, parent_id)` für die wichtigsten Beziehungen (siehe ADR-2); Schematest erweitert.
* **S9 Pen-Test-Checkliste (intern).** IDOR (inkl. `Find`), Host-Header-Injection, Token-Replay zwischen Mandanten, Cache-Poisoning, Timing der Mandantenerkennung, RLS-Umgehung über `SECURITY DEFINER`-Funktionen/Views (keine verwenden).

**Abnahme.** Contract-Tests laufen im Kern (SQLite: EF-Filter) und auf PostgreSQL (EF-Filter **und** RLS) grün; ein absichtlich eingebauter Filterfehler wird von RLS **und** vom Test abgefangen.
**Standalone-Wirkung.** Zusätzliches Claim `tid`; Alt-Token ohne `tid` werden einmalig ungültig (Teil der bereits notwendigen Neuanmeldung aus F3).

---

### F7: Geschlossenes Repo und Mandantenkatalog

**Ziel.** Der erste lauffähige Managed-Host mit mehreren Mandanten in **einer** Datenbank (noch ohne Komfort).

**Stufen**

* **S1 Repo-Aufbau.** Struktur aus 4.1, CI (Build, Test, Container-Image), Geheimnisverwaltung, proprietäre Lizenzdatei, Abhängigkeits-Scan. Der Kern kommt **als NuGet-Paket** (Vorabversion; lokaler Override über `UseLocalCore` nur zur Entwicklung), zentrale Paketverwaltung mit einer Variable `UniVereinCoreVersion`; CI prüft, dass alle Hosts dieselbe Version nutzen.
* **S2 Katalog.** EF-Modell nach 4.4 im Schema `platform` (zuerst `Tenants`, `TenantDomains`, `TenantKeys`, `TenantStorage`); eigenes Migrations-Setup mit Rolle `app_migrator`.
* **S3 Datenbank-Bootstrap.** Skript/Migration für Rollen (`app_tenant`, `app_migrator`, `platform_worker`, `catalog_reader`), Rechte, Schemas; nach jeder Kern-Migration `TenantRlsScriptGenerator` ausführen;
  **Start-Prüfung**: Der Host startet nicht, wenn eine Mandantentabelle keine Policy hat oder die App-Rolle `BYPASSRLS`/Eigentümerrechte besitzt.
* **S4 `CatalogTenantResolver`.** Host ⇒ Mandant, Cache mit kurzer TTL und negativem Cache, Invalidierung bei Statusänderung. Reservierte Slugs (`www`, `admin`, `api`, `status` …). Unbekannt ⇒ neutrale 404-Seite.
* **S5 Verbindung.** `ITenantConnectionInitializer` aktiviert RLS (`app.tenant_id`); **eine** Verbindungszeichenfolge, ein Npgsql-Pool; Pool-Größe und Timeouts dimensioniert.
* **S6 `CloudEditionInfo`.** Edition `Managed`: Capabilities `Backup`, `Restore`, `VersionCheck`, `Demo` aus. Managed-Image ohne `postgresql-client`.
* **S7 Statusgate.** Middleware für `Suspended`, `PendingDeletion`, `Provisioning`.
* **S8 Handbuch-Provisionierung (Skript).** Mandant per CLI anlegen (Vorgriff auf F8), damit Contract-Tests mit echtem Postgres laufen.
* **S9 Zwei Hosts.** `TenantHost` (Kern + `Cloud.Tenancy`, nur `app_tenant`/`catalog_reader`, **keine** Schreibrechte auf den Katalog, keine KMS-/Löschrechte) und `PlatformHost` (`Cloud.Platform`, `platform_worker`, `app_migrator`). Test in der CI: Der TenantHost-Prozess kann sich mit seinen Zugangsdaten
  nicht als `platform_worker` anmelden und sieht keine fremden Mandantendaten; eigene Images, eigene Hostnamen. Erste tenant-seitige Zusatz-API `GET /cloud/account` als Beispiel für das Paketmodell.
* **S10 Contract-Tests in der Cloud-CI.** `TenantIsolationContractTests` gegen Postgres (Testcontainers), zwei Mandanten, RLS aktiv.

**Abnahme.** Zwei Mandanten unter zwei Subdomains lokal (`*.localtest.me`), getrennte Logins, getrennte Daten, getrennte Belege, Contract-Tests und Schematest grün.
**Risiko.** Mandantenerkennung als zentrale Schwachstelle (Cache, Fehlkonfiguration); Konfigurationsfehler bei Rollen/RLS ⇒ Start-Prüfung als Sicherung.

---

### F8: Provisioning und Lebenszyklus

**Ziel.** Mandanten automatisiert anlegen, sperren, löschen. Weil es keine Datenbank je Mandant gibt, sind Anlegen und Löschen reine Datenoperationen.

**Stufen**

* **S1 Job-Automat.** `ProvisioningJobs`/`JobSteps`, idempotente Schritte aus 4.5, Wiederaufnahme nach Absturz, Sperre gegen Doppelausführung (Advisory Lock).
* **S2 Anlegen.** Katalogzeile ▸ Schlüssel ▸ `IReferenceDataSeeder` im Mandantenkontext (Kategorien, Beitragsplan, Standardeinstellungen; **neue GUIDs**) ▸ Quote.
* **S3 Schlüssel.** DEK erzeugen, mit KEK umhüllen, in `TenantKeys` speichern; `IKeyProvider` lädt und cached den entschlüsselten DEK im Speicher (kurze TTL, nie im Log).
* **S4 Erstadmin.** Cloud-Variante von `IInitialAdminProvisioner`: Einladung (Identity-Token) per Plattform-Mail, **kein** Standardpasswort.
* **S5 Statusübergänge.** `Suspend`/`Resume` (sofort wirksam über Cache-Invalidierung), `ScheduleDeletion` mit Karenz, `CancelDeletion`.
* **S6 Löschung.** Nach Karenz: optional letztes Mandanten-Paket als Export ▸ Zeilen aller Mandantentabellen in Abhängigkeitsreihenfolge **in Batches** löschen (Fortschritt im Job, kleine Transaktionen, Lastdrosselung) ▸ Belege löschen,
  soweit die Aufbewahrungsfrist es erlaubt (sonst gesperrt und mit Ablaufdatum verzeichnet, rechtlich klären) ▸ DEK vernichten ▸ Katalog auf `Deleted`, Löschprotokoll ohne Personendaten.
  Backups altern nach Plan; Crypto-Shredding macht verbleibende Kopien unlesbar. Danach Autovacuum beobachten (Aufblähen), bei großen Löschungen manuelles `VACUUM` einplanen.
* **S7 Fehlerpfade.** Abbruch in jedem Schritt testen; Kompensation (Abbruch vor `Active` ⇒ gleicher Löschablauf); Alarm bei hängenden Jobs; Test, dass nach Löschung **keine** Zeile mit der `tenant_id` übrig ist (gegen die Klassifikation aus F4 S2 geprüft).

**Abnahme.** Ende-zu-Ende: Mandant anlegen ⇒ Einladung ⇒ Login ⇒ Daten und Belege ⇒ Sperren ⇒ Login blockiert ⇒ Löschung ⇒ keine Zeilen, kein Schlüssel; andere Mandanten unberührt.

---

### F9: Plattform-Identität und Superuser

**Ziel.** Nur Superuser dürfen Mandanten verwalten; strenge Absicherung.

**Stufen**

* **S1 Eigene Identity (im `PlatformHost`, nie im TenantHost).** `PlatformUser`/Rollen (`SuperAdmin`, `Support`, `Billing`, `ReadOnly`), eigenes Schema `platform` mit eigener Rolle (Control Plane), eigener Cookie-/Token-Issuer,
  **MFA verpflichtend** (TOTP oder WebAuthn/Passkeys), kurze Sitzung, IP-Einschränkung optional, getrennter Hostname (`admin.…`).
* **S2 Autorisierung.** Policies pro Aktion (Mandant anlegen, sperren, löschen, Backup lesen, Restore, Impersonation); „Gefährliche Aktionen“ erfordern erneute MFA
  und optional Vier-Augen-Freigabe.
* **S3 Support-Zugriff.** `SupportAccessGrants`: Zugriff auf einen Mandanten nur mit Grund/Ticket, zeitlich begrenzt (z. B. 60 min), sichtbar für den Mandanten-Admin
  (Eintrag im Mandanten-Audit „Plattform-Support hat zugegriffen“) und im Plattform-Audit. Impersonation-Token trägt Claim `impersonated_by`, erlaubt keine 2FA-/Passwortänderung. Der PlatformHost stellt es aus; der TenantHost akzeptiert es nur mit einem eigenen, kurzlebigen Plattform-Signaturschlüssel (KMS-Signatur, der private Schlüssel verlässt das KMS nicht), getrennt vom Mandanten-JWT-Schlüssel.
* **S4 Break-Glass.** Notfallzugang dokumentieren (offline gelagert, jede Nutzung alarmiert).
* **S5 Audit.** `PlatformAuditLog` append-only (Datenbankrechte: nur `INSERT`), Hash-Verkettung optional, Export an externes SIEM.

**Abnahme.** Ein Mandanten-Admin kann nie Plattformfunktionen erreichen (Test: Mandantentoken gegen `PlatformApi` ⇒ 401, Plattformtoken gegen Mandanten-API ⇒ 401, solange keine Impersonation).

---

### F10: Backup, Wiederherstellung und Mandanten-Paket

**Ziel.** Verlässliche Sicherung der gemeinsamen Datenbank und **Einzelmandanten-Operationen**, ohne Admin-Pfade im Mandanten.

**Stufen**

* **S1 Cluster-Backup.** WAL-Archivierung und Basis-Backups (z. B. pgBackRest/WAL-G) in verschlüsselten Objektspeicher, getrennte Zugangsdaten, Aufbewahrung nach Plan, Replikat (Hochverfügbarkeit, Failover-Test).
* **S2 Logische Voll-Dumps.** Nächtlicher `pg_dump` der Datenbank über den Worker, Prüfsumme, Verschlüsselung, Eintrag in `BackupRuns`.
* **S3 Mandanten-Paket (Bibliothek im Kern, PR im offenen Repo).** `ITenantDataPackager`: Export aller `ITenantEntity`-Tabellen als NDJSON in Abhängigkeitsreihenfolge, Manifest (Schemaversion, Zeilenzahlen, Prüfsummen, Belegliste mit SHA-256),
  Import mit **Ersetzen** des Mandanten in einer Transaktion (Löschen rückwärts, Einfügen vorwärts, Prüfung der Zeilenzahlen), Löschmodus. Läuft nur mit Rolle `platform_worker`. Tests: Roundtrip über alle Entities (Test schlägt fehl, wenn eine Entity fehlt),
  Schema-Versionsabgleich, Verhalten bei Zeilenanzahlen im Millionenbereich (Streaming, kein Voll-Laden).
* **S4 Einzelmandanten-Restore (nur Superuser).** Anfrage ⇒ Vier-Augen-Freigabe ⇒ Cluster-Backup bis zum gewünschten Zeitpunkt in eine **Wegwerf-Datenbank** zurückspielen ⇒ Mandanten-Paket ziehen ⇒ Plausibilitätsprüfung ⇒
  in die Produktion einspielen (Mandant kurz im Status „Wartung“) ⇒ Protokoll. Die anderen Mandanten bleiben unberührt. Für den Fall eines **Gesamtausfalls** zusätzlich dokumentierter Voll-Restore (PITR).
* **S5 Belege-Konsistenz.** Nach ADR-10: Belege werden nicht vor Ablauf der Aufbewahrung physisch gelöscht; beim Einzelmandanten-Restore prüft der Import jede Beleg-SHA-256 gegen den Speicher und meldet Abweichungen. Bei O2 zusätzlich Objektversionierung/Object Lock.
* **S6 Restore-Übungen.** Automatisiert und regelmäßig (Wegwerf-Umgebung, Smoke-Tests, Messung RTO/RPO), sowohl Cluster-Restore als auch Einzelmandanten-Restore.
* **S7 Datenexport (Portabilität).** Worker erzeugt das Paket als ZIP (CSV/JSON + Belege + SEPA-Mandate), Download-Link nur für den Mandanten-Admin, zeitlich begrenzt, Eintrag im Mandanten-Audit.
* **S8 Kein Rückweg.** Test: Managed-Image enthält weder `pg_dump` noch `psql`; `/backup*` nicht gemappt; Upload-Limit 10 GB im Proxy entfernt; die Rolle `app_tenant` hat kein `COPY ... PROGRAM`, keine Superuser-Rechte.

**Abnahme.** Ein real geprobter Einzelmandanten-Restore (Mandant A auf Stand von gestern, Mandant B unverändert) und ein geprobter Voll-Restore; Alarm bei fehlgeschlagenen Backups.
**Risiko.** Ein Fehler im Paket-Import betrifft produktive Daten ⇒ Import nur nach Trockenlauf (Zeilenzahlen, Prüfsummen), vorherigem Mandanten-Paket-Export als Rückfall und mit Wartungsstatus.

---

### F11: Belege, Dateispeicher und Verschlüsselung

**Ziel.** ADR-10 umsetzen: isolierte, konsistente, revisionsfähige Belege und mandantenspezifische Schlüssel.

**Stufen**

* **S1 `DbFileStorage` (Kern, falls Entscheidung E16 = O3 oder als Pilot).** Tabelle `ReceiptFileContents (tenant_id, file_id, data bytea)` getrennt von `ReceiptFiles`; Streaming per Npgsql-Streams; Größen-/Typprüfungen
  (`FileSignatureHelper`, 10 MB) bleiben; RLS gilt automatisch; Test mit parallelen Uploads zweier Mandanten.
* **S2 `S3FileStorage` (Cloud, falls O2).** Präfix `tenants/{id}/receipts/{fileId}`, Bucket-/IAM-Richtlinie, serverseitige Verschlüsselung, Versionierung/Object Lock, Lebenszyklusregeln.
* **S3 Speicherwechsel.** `storage_kind` je Datei; Migrationsjob verschiebt Dateien zwischen Speichern (prüfsummenbasiert, wiederaufnehmbar), nutzbar für Silo-Kunden (Dateisystem ⇒ gemeinsamer Speicher) und für Pilot ⇒ Produktion.
* **S4 Aufbewahrung und Löschung.** Löschjob für Belege erst nach Ablauf der Frist (Standardwert und Kundenwunsch rechtlich klären), Sperre bei laufender Aufbewahrungspflicht, Protokoll. Verhindert Lücken zwischen Datenbank-PITR und Dateien.
* **S5 Integritäts- und Waisenjob.** Dateien ohne Zeile (älter als 24 h) aufräumen; Zeilen ohne Datei als Alarm; Stichproben-Prüfung der SHA-256; Bericht pro Mandant in der Plattformkonsole.
* **S6 Anwendungsseitige Verschlüsselung (optional).** Zufälliger Dateischlüssel, umhüllt mit dem Mandanten-DEK; Crypto-Shredding wirkt dann auch auf Belege.
* **S7 DEK- und HMAC-Rotation.** Re-Encrypt-Job je Mandant für verschlüsselte Spalten (IBAN/BIC, E-Mail, TOTP, Mail-Passwort), KEK-Rotation (nur Umhüllen); alle Stellen, an denen `CryptoService.Hash` für Suche/Eindeutigkeit dient (Inventar F0 S2),
  werden während der Umstellung doppelt gehasht und danach bereinigt.
* **S8 Quoten und Metering.** `size_bytes` je Mandant ⇒ `TenantStorage.UsedBytes` ⇒ Entitlements (F14), klare Fehlermeldung bei Überschreitung (neuer `ApiErrorCodes`-Wert).
* **S9 Virenscan-Hook.** `IFileScanner` mit optionalem ClamAV im Managed-Betrieb; Dateien erst nach Freigabe abrufbar.
* **S10 Zugriffsprotokoll** auf Schlüssel (KMS-Audit) und Belegzugriffe (Audit-Eintrag bei Export).

**Abnahme.** Beleg-Upload/-Abruf/-Export für zwei Mandanten strikt getrennt (Fremd-ID ⇒ 404); Einzelmandanten-Restore (F10) liefert alle Belege mit korrekter Prüfsumme; Mandant mit rotiertem Schlüssel bleibt lesbar;
Löschen des DEK macht Testdaten und Testbelege unlesbar.

---

### F12: Schemamigrationen im Betrieb

**Ziel.** Updates ohne Ausfall und ohne Datenrisiko für **die eine** große Datenbank.

**Stufen**

* **S1 Ein kontrollierter Migrationslauf.** Worker-Job mit Advisory Lock, `lock_timeout`, Zeitbudget; danach RLS-Skript (F7 S3); `Database:AutoMigrate=false` im Managed-Host. Ist das Schema zu alt, antwortet der Host mit Wartungsseite (503).
* **S2 Kompatibilitätsfenster.** Regel: **App-Version N läuft mit Schema N−1 und N** (Expand/Contract), weil bei Rolling-Deployment alte und neue Instanzen gleichzeitig laufen. Destruktive Migrationen nur im Folge-Release. CI-Prüfung erkennt
  `DropColumn`/`DropTable`/`AlterColumn` ohne Marker.
* **S3 Sperrarme DDL.** Regeln für große Tabellen (`CREATE INDEX CONCURRENTLY`, `ADD COLUMN` mit konstantem Default, `NOT VALID` + `VALIDATE CONSTRAINT`, Backfills in Batches als Hintergrundjob). Prüfwerkzeug oder Review-Liste (Anhang 10.3).
* **S4 Canary über Feature-Gates.** Weil alle Mandanten dasselbe Schema teilen, entfällt „erst 1 % der Datenbanken“. Stattdessen: neue Funktionen hinter mandantenbezogenen Gates (`IFeatureGate`), zuerst interne Test-Mandanten, dann Wellen.
* **S5 Rollback.** Forward-Fix-Strategie; vor jeder Migration PITR-Zeitpunkt merken; Not-Rollback durch Restore (F10). Migrationen werden **vorab auf einer Kopie** der Produktivdaten (anonymisiert oder per PITR-Klon) gemessen.
* **S6 Lange Datenmigrationen** (Backfills, Re-Encrypt, Speicherwechsel) als drosselbare Hintergrundjobs mit Fortschritt je Mandant.

**Abnahme.** Testlauf mit 200 synthetischen Mandanten und realistischem Datenvolumen: Migration unter Last ohne Anfragefehler; gemessene Sperrzeiten dokumentiert.

---

### F13: Plattform-Konsole, Onboarding, Branding

**Ziel.** Bedienoberfläche für Betrieb und Kunden.

**Stufen**

* **S1 Konsole (Superuser) als eigene Verwaltungs-App.** Eigenständige SPA im Cloud-Repo (`console/`), spricht nur mit der Plattform-API des `PlatformHost` (eigener Hostname, Plattform-Identity, MFA). Funktionen: Mandantenliste (Status, Plan, Größe, letzte Aktivität), Detailseite, Aktionen (anlegen, sperren, löschen, Export, Restore anfordern, Support-Zugriff),
  Audit-Ansicht, Job-Ansicht.
* **S1b Kunden-Selbstbedienung (klein beginnen).** Mandanten-Admins erreichen Plan, Nutzung, Datenexport-Antrag und Support-Protokoll über die tenant-seitigen `/cloud/*`-Endpunkte (Paket `Cloud.Tenancy`) und einen Link auf das Kundenportal des Zahlungsanbieters. Eine eigene Kunden-App erst bei Bedarf (E22).
* **S2 Selbstregistrierung (optional).** Öffentliche Anmeldung eines neuen Vereins: Slug-Prüfung, E-Mail-Bestätigung, Captcha/Missbrauchsschutz, Anbieter-Verifikation,
  Test-/Trial-Phase mit Ablauf; Rate-Limit, Wegwerf-Mail-Sperre.
* **S3 Domains.** Eigene Domain anbinden (DNS-Prüfung, ACME), Zertifikatsstatus in der Konsole.
* **S4 Branding.** Logo/Name stammen aus `WebPageConfig` des Mandanten (bereits vorhanden); Managed-spezifische Kopfzeile/Fußzeile (Impressum/Datenschutz des Betreibers) über Hook im Kern-Frontend
  (`window.__UV_CONFIG__`/Capabilities), ohne Cloud-Code im offenen Frontend.
* **S5 Mandanten-Frontend.** Im Managed-Modus: keine Backup-Seite, keine Update-Hinweise, Hilfe-/Support-Link, Hinweis auf Datenexport-Antrag, ein generischer Menüpunkt „Konto & Abrechnung“ (Capability `CloudAccount`, Ziel-URL kommt aus `GET /web-page-config`, der Aufruf geht an `/cloud/account`). Das offene Frontend enthält dafür nur diese generische Seite, keinen Cloud-spezifischen Code.
* **S6 Barrierefreiheit/Mehrsprachigkeit** der Konsole (DE/EN wie das Hauptfrontend, `i18n.ts`).

**Abnahme.** Ein Superuser legt einen Mandanten über die Konsole an; der Erstadmin kann sich nach der Einladung anmelden.

---

### F14: Pläne, Entitlements, Abrechnung

**Ziel.** Kommerzielle Steuerung.

**Stufen**

* **S1 Pläne/Limits.** Vorschläge: Mitgliederzahl, Speicher für Belege, Anzahl Benutzer, optionale Funktionen (z. B. SEPA/EÜR/Öffentlicher Kalender). `IEntitlementProvider` im Kern (Default unbegrenzt)
  und gezielte Prüfpunkte (`MemberService`, `ReceiptService`, `UsersController`); bei Überschreitung weiche Sperre (Lesen erlaubt, Anlegen blockiert) mit klarer Fehlermeldung (neuer `ApiErrorCodes`-Wert).
* **S2 Metering.** `IUsageReporter` meldet Tageswerte an die Control Plane; keine personenbezogenen Daten, nur Zähler.
* **S3 Zahlungsanbieter.** Abonnements, Webhooks (signiert, idempotent), Rechnungen, Mahnwesen, Karenz ⇒ `Suspended` (nie sofort löschen).
* **S4 Steuer/Rechnung.** Umsatzsteuer, Reverse-Charge, Rechnungsnummernkreis (GoBD), Belegaufbewahrung beim Betreiber.
* **S5 Plan-Wechsel** (Up-/Downgrade) mit Daten über Limit: Verhalten klar definieren, nicht destruktiv.

**Abnahme.** Testkunde bucht Plan, Limit greift, Zahlungsausfall führt zu Sperre, Zahlung hebt sie auf.

---

### F15: Betrieb, Beobachtbarkeit, Skalierung

**Ziel.** Dauerbetrieb mit Alarmen, Kapazitätsplanung und Schutz vor „rauschenden Nachbarn“ in der gemeinsamen Datenbank.

**Stufen**

* **S1 Telemetrie.** Metriken (OpenTelemetry) mit Label `tenant` nur aggregiert oder gehasht im SIEM; Logs ohne Personendaten (Sanitizer existiert), zentrale Ablage mit Retention.
* **S2 Alarme.** Fehlerquote, Latenz, Backup-Fehler, Job-Rückstand, Migrations-Fehler, Zertifikatsablauf, Replikationsverzug, Speicher-/Verbindungsauslastung, RLS-Startprüfung, Waisen-Belege.
* **S3 Noisy Neighbor.** Limits je Mandant (Anfragen/min, gleichzeitige Verbindungen/Anfragen, Argon2-Slots, Mail/Stunde, Importgröße), `statement_timeout` und Kommando-Timeouts, Fairness bei Hintergrunddiensten (Warteschlange mit Rundlauf über Mandanten),
  Auswertungen (EÜR, Finanzanalyse) bei Bedarf auf einem Lese-Replikat.
* **S4 Datenbank-Skalierung.** Pool-Dimensionierung, optional PgBouncer (Transaktionsmodus ⇒ `set_config(..., true)` je Transaktion; Test); Autovacuum-Tuning; **Partitionierung nach Hash von `tenant_id`** für die größten Tabellen
  (Audit-Log, Beiträge, Benachrichtigungen), sobald Messwerte es verlangen; Index-/Bloat-Überwachung.
* **S5 Horizontale App-Skalierung.** Mehrere Host-Instanzen: Lockout-/Rate-Limit-Speicher verteilen (Redis), Data-Protection-Schlüssel geteilt, `CalendarMailQueue` ⇒ persistente Queue (Outbox-Tabelle mit `tenant_id`), SignalR-Backplane.
* **S6 Ausweichoption Shard.** Falls eine Datenbank nicht mehr reicht: Katalogspalte `Shard`, mehrere Datenbanken **gleicher Struktur**, ein Mandant liegt in genau einer; Verschieben per Mandanten-Paket (F10 S3). Das ändert nichts am Kern.
* **S7 Hochverfügbarkeit.** Failover-Konzept, Wartungsfenster, Statusseite, Runbooks für DB-Ausfall (Blast Radius: alle Mandanten).
* **S8 Last- und Chaos-Tests** (Verbindungsabbrüche, DB-Failover, langsamer Objektspeicher, ein Mandant mit extremen Datenmengen).
* **S9 Kostenmodell** (Kosten je Mandant) als Grundlage der Preise.

**Abnahme.** Last-Test mit 500 Mandanten und Spitzenlast; ein absichtlich „lauter“ Mandant beeinträchtigt die anderen messbar nicht; dokumentierte Runbooks für die häufigsten Störungen.

---

### F16: Recht, Datenschutz, Sicherheit (parallel, ab F0)

**Ziel.** Betriebsfähigkeit im rechtlichen Sinne.

**Arbeitspakete**

* **AV-Vertrag** (Art. 28 DSGVO), TOM-Katalog, Verzeichnis der Verarbeitungstätigkeiten, Unterauftragnehmerliste (Hosting, Objektspeicher, Mail, Zahlung), Standort EU.
* **Löschkonzept** (Fristen, Aufbewahrung von Buchungsdaten vs. Löschpflicht, Crypto-Shredding, Backup-Nachlauf).
* **Datenportabilität und Auskunft:** Export-Prozess aus F10 S6 beschreiben.
* **Datenschutzfolgenabschätzung** prüfen (Finanz-/Mitgliedsdaten, IBAN).
* **Sicherheit:** Pen-Test (extern) vor Go-Live, Schwachstellenmanagement (Dependabot/Trivy existieren: `.trivyignore`), Incident-Response-Plan mit Meldefristen (72 h), Zugriffskonzept Betrieb.
* **Rechtstexte:** AGB, Datenschutzerklärung, Impressum des Betreibers, SLA.
* **Lizenzprüfung** aller Abhängigkeiten für den kommerziellen Betrieb (QuestPDF u. a., siehe ADR-9).
* **Zertifizierung** (optional): ISO 27001 / BSI C5 als Vertriebsargument, erst bei Bedarf.
* Hinweis: Das ist **keine Rechtsberatung**; die Texte brauchen juristische Prüfung.

---

### F17: Migration von Bestandsdaten (Standalone ⇄ Managed)

**Ziel.** Wechsel in beide Richtungen ohne Datenverlust. Basis ist das Mandanten-Paket (F10 S3).

**Stufen**

* **S1 Import in Managed (Onboarding).** Superuser-Funktion: Standalone-Voll-Backup (`database.sql` + `receipts/`) in einer **isolierten Wegwerf-Datenbank** einspielen (nie in die Produktions-DB; Prüfung: nur erwartete Tabellen, keine Rollen/Extensions/`\`-Befehle,
  Schemaversion prüfen und ggf. dort migrieren) ⇒ Paket mit **neuer `tenant_id`** erzeugen ⇒ **ID-Umschlüsselung für kollidierende Konstanten** (die sieben festen GUIDs aus `Program.cs` werden durch neue ersetzt, alle Verweise mit; alternativ nur der Schlüssel-Lookup,
  falls F4 S9 die Kollision schon beseitigt hat) ⇒ Verschlüsselung umschlüsseln (alter `CRYPTO_KEY` des Kunden ⇒ Mandanten-DEK; der Kunde übergibt den Schlüssel einmalig, er wird danach vernichtet) ⇒ Benutzer mit gültigem Altformat-Hash (F3 S2) ⇒
  Belege in den gewählten Speicher (ADR-10, SHA-256 prüfen) ⇒ Buchungs- und Quittungsnummern unverändert übernehmen und Zähler fortschreiben ⇒ Plausibilitätsbericht (Zeilenzahlen vorher/nachher, Summen aus Finanzanalyse).
* **S2 Silo ⇒ gemeinsame DB.** Für Kunden aus dem Silo-Zwischenschritt derselbe Ablauf, mit anschließender Abschaltung der Silo-Instanz nach Parallelbetrieb und Kundenfreigabe.
* **S3 Export aus Managed (Rückweg).** Mandanten-Paket (F10 S7) plus Konverter in ein Kern-kompatibles Voll-Backup (ZIP mit `database.sql` und `receipts/`), damit Kunden zu Standalone zurückkehren können. Plattformprozess auf Antrag, kein Endpunkt im Mandanten.
* **S4 Altlasten.** `UniVerein.DbMigrator` (MariaDB) bleibt Altwerkzeug; Dokumentation, ab wann entfernbar.
* **S5 Testkatalog.** Roundtrip Standalone ⇒ Managed ⇒ Standalone; Buchungsnummern, Quittungen, Mitgliedsnummern, SEPA-Mandate unverändert; zwei Imports nacheinander kollidieren nicht.

**Abnahme.** Echter Altbestand (anonymisiert) importiert, Prüfbericht ohne Abweichungen, zweiter Import eines anderen Altbestands in dieselbe Datenbank ohne Kollision.

---

### F18: Rollout

**Stufen**

* **S1 Interne Pilotphase** (eigene Vereine), Fehlerbudget, Support-Prozess.
* **S2 Geschlossene Beta** (5 bis 10 Vereine) mit Feedback-Schleife, kostenlose Phase.
* **S3 Preisgestaltung** ableiten (F15 S8), Vertragswerk final (F16).
* **S4 Öffentlicher Start**, Statusseite, SLA, Support-Zeiten.
* **S5 Nachlauf:** Roadmap für mandantenübergreifenden Login (OIDC), Partner-/Verbandsstrukturen (Dachverband mit mehreren Vereinen), API-Zugänge.

---

## 6. Querschnittsthemen

### 6.1 Teststrategie

| Ebene | Inhalt | Wo |
|---|---|---|
| Unit | Hasher, Normalizer, Capability-Logik, Tenant-Cache | Kern |
| Integration | Auth-Flows, Rollenmatrix, Backup (Standalone), Seeder, Hintergrunddienste mit zwei Mandanten | Kern (SQLite) |
| Contract | `TenantIsolationContractTests`, Edition-Matrix (Standalone/Managed/Demo × Endpunkte) | Kern, geerbt im Cloud-Repo (Postgres) |
| Schema/RLS (Postgres) | jede Mandantentabelle: `tenant_id` NOT NULL, führender Index, RLS-Policy; Rolle `app_tenant` sieht ohne Kontext nichts | Kern + Cloud (Testcontainers) |
| Architektur | kein `new AppDbContext`, keine statischen Mandantenzustände, Abhängigkeitsrichtung (Core ⇏ Cloud) | Kern |
| E2E | Playwright: Login, Backup sichtbar/unsichtbar, Einladung annehmen, Konsole | Kern + Cloud |
| Migration | Altdaten-Fixtures (Hashes, verschlüsselte E-Mails) durch alle Identity-Stufen | Kern |
| Last/Chaos | Mandantenanzahl, Pools, DB-Failover | Cloud |
| Restore-Übung | automatisiert, regelmäßig | Cloud |

SQLite bleibt als schnelle Testbasis, **Postgres-Tests (Testcontainers)** werden für Contract-/Migrationstests ergänzt, weil RLS, Rollen, Pooling und Locks nur dort real sind.

### 6.2 CI/CD

* Kern: bestehende Workflows (`ci.yml`, `update-notices.yml`, `cleanup-packages.yml`) erweitern: Paketbau, Veröffentlichung von Vorabversionen, Trivy.
* Cloud: Build gegen **gepinnte** Kernversion plus nächtlicher Build gegen Kern-`main` (Frühwarnung bei Vertragsbrüchen).
* Release-Kette: Kern-Tag ⇒ Pakete ⇒ Cloud-Update-PR (automatisch) ⇒ Canary-Rollout.

### 6.3 Versionierung und Vertragspflege

* SemVer für `Abstractions`/`Core`. **Minor** = neue optionale Verträge, **Major** = Bruch. Verträge werden bevorzugt **erweitert** (Default-Implementierungen/Overloads) statt geändert.
* Eine Datei `docs/extension-contract.md` listet alle öffentlichen Verträge; Änderungen daran brauchen eine Zeile im `CHANGELOG.md` unter „Extension API“.
* API-Kompatibilitätsprüfung (z. B. `Microsoft.CodeAnalysis.PublicApiAnalyzers`) für die Pakete.

### 6.4 Frontend

* Ein Frontend für beide Modi; Unterschiede nur über Capabilities und Branding-Konfiguration.
* Login: Im Managed-Modus kennt die Seite den Mandanten aus dem Host, Anzeige von Vereinsname/Logo (öffentlicher Branding-Endpunkt, keine sensiblen Daten).
* Neue Seiten im Kern (F3): Passwort vergessen, Passwort zurücksetzen, Einladung annehmen, Passwort-Änderung erzwingen.
* Die Plattform-Konsole ist eine **eigene Anwendung** im geschlossenen Repo (keine Cloud-Routen im offenen Frontend).
* nginx/Caddy: Managed nutzt eine eigene Proxy-Konfiguration; im offenen Repo bleibt `nginx.conf` für Standalone. `X-Forwarded-Host` nur von vertrauten Proxys.

### 6.5 Konventionen

* Ein C#-Typ pro Datei, Dateiname = Typname; **Klassen statt Records** (auch für kleine unveränderliche Datenhalter: Konstruktor + get-only-Eigenschaften).
* Commit-Nachrichten `UV-xx: …`, ein Ticket-Branch mit mehreren Commits, keine Pull Requests je Stufe.
* `CHANGELOG.md`: Abschnitt `[Unreleased]`, Bruchstellen **fett**, ein Eintrag je Stufe mit Ticketschlüssel.
* Logging: Präfix `Klasse: Methode ->`, keine Geheimnisse, keine Mandanteninhalte.
* Kein neuer Cloud-Bezug in Kern-Namen („Tenant“ ist ein neutrales Konzept, „Managed“ nur als Edition).

### 6.6 Dokumentation

* `docs/` im Kern: Architekturübersicht, Extension Guide, ADRs, Betriebsdoku Standalone (Compose, Updates, Backup), „Edition und Capabilities“.
* Privat: Runbooks, Notfallhandbuch, Restore-Anleitung, On-Call, Onboarding-Checkliste.

---

## 7. Risiken und Gegenmaßnahmen

| # | Risiko | Wahrscheinlichkeit | Auswirkung | Gegenmaßnahme |
|---|---|---|---|---|
| R1 | Mandanten-Datenleck in der gemeinsamen Datenbank (vergessener Filter, Raw SQL, `Find`, Cache, Hub, Log) | **mittel bis hoch** | **kritisch** | Sechs Schutzschichten (ADR-2): Filter, Schreibwächter, RLS (fail closed), Analyzer-Verbote, Contract-/Schema-/Architekturtests, Start-Prüfung; Pen-Test; Code-Review-Checkliste |
| R2 | Identity-Migration bricht Logins/2FA | mittel | hoch | Kleine Stufen, Rehash statt Massenmigration, Altspalten bleiben, Fixture-Tests mit Altdaten, Rückfallplan |
| R3 | Identity-Defaults heben Sicherheitsentscheidungen auf (Lockout, Recovery-Codes im Klartext) | mittel | hoch | Explizite Konfiguration + Tests, ADR-3-Tabelle als Review-Liste |
| R4 | Backup/Restore im Managed-Modus doch erreichbar (ein hochgeladener Dump könnte **alle** Mandanten überschreiben) | niedrig | **kritisch** | Nicht gemappt, Image ohne Clientwerkzeuge, DB-Rolle ohne Rechte, Test in CI, Proxy-Limits entfernt |
| R5 | Rauschende Nachbarn und Tabellenwachstum in einer Datenbank | hoch | mittel | Limits je Mandant, Timeouts, führende `tenant_id`-Indizes, Replikat für Auswertungen, Partitionierung, Shard-Option, Lasttests |
| R6 | Migration auf großer gemeinsamer Datenbank sperrt oder scheitert (betrifft **alle**) | mittel | hoch | Expand/Contract, sperrarme DDL, Messung auf Kopie, Advisory Lock, `lock_timeout`, Feature-Gates statt Teil-Rollout, Forward-Fix |
| R7 | Großer Refactor (F4/F5) kollidiert mit Feature-Entwicklung | hoch | mittel | Feature-Freeze-Fenster, kurze Branches, mechanische Commits getrennt von Logikänderungen |
| R8 | Kernänderungen brechen das geschlossene Repo | mittel | mittel | SemVer, Nightly-Build gegen `main`, Contract-Tests, API-Analyzer |
| R9 | Rechtliche Lücken (AVV, Löschkonzept, Lizenzen) | mittel | hoch | F16 ab Tag 1, juristische Prüfung, QuestPDF-/Lizenzprüfung vor Go-Live |
| R10 | Dritte betreiben den Kern ebenfalls als SaaS | mittel | mittel | Marke, Betrieb/Support als Mehrwert, ggf. Lizenzentscheidung (ADR-9) |
| R11 | Einzelperson als Engpass (Betrieb, Support, Sicherheit) | hoch | hoch | Frühe Automatisierung, Runbooks, begrenzte Betaphase, Managed-Postgres statt Eigenbetrieb |
| R12 | Verschlüsselungsschlüssel verloren/kompromittiert | niedrig | **kritisch** | KMS/Vault, Envelope, Rotation, getrennte Zugriffe, getestete Wiederherstellung |
| R13 | Argon2-Last (64 MiB je Login) bei vielen Mandanten | mittel | mittel | Parallelitätslimit, Rate-Limits, Speicherplanung |
| R14 | Host-Header-/Subdomain-Takeover, Phishing über eigene Domains | niedrig | hoch | Reservierte Slugs, DNS-Verifikation, strenge Host-Allowlist, keine freien `PublicBaseUrl` im Managed-Modus |
| R15 | Standalone-Nutzer verlieren Funktionen oder werden verunsichert | niedrig | mittel | Klare Kommunikation: nichts verschwindet aus dem Kern; Changelog-Hinweise |
| R16 | `Find`/`FindAsync`, Raw SQL oder `ExecuteSql*` umgehen Filter | hoch | **kritisch** | Analyzer-Verbote (F4 S5), RLS als zweite Sperre, Test mit Fremd-IDs je Endpunkt |
| R17 | Kind-Satz zeigt auf Eltern-Satz eines anderen Mandanten (Fremdschlüsselprüfung umgeht RLS) | niedrig | hoch | Schreibwächter in `SaveChanges`, zusammengesetzte Fremdschlüssel (F6 S8), Konsistenzjob |
| R18 | Beleg-Dateien und Datenbank laufen auseinander (Waisen, fehlende Dateien nach Restore) | mittel | hoch | Datei-zuerst-Upload mit Waisenjob, verzögertes physisches Löschen, SHA-256, Restore-Prüfung, Object Lock |
| R19 | Ausfall der einen Datenbank trifft alle Mandanten | niedrig | **kritisch** | Replikat + Failover, PITR, Runbooks, Statusseite, Shard-Option, regelmäßige Restore-Übung |
| R20 | Einzelmandanten-Restore/-Import ist fehleranfällig und greift in Produktivdaten ein | mittel | hoch | Trockenlauf, vorheriger Export als Rückfall, Wartungsstatus, Tests über alle Entities, Probe in F10 |
| R21 | Feste Seed-GUIDs kollidieren zwischen Mandanten | **sicher, wenn nicht behoben** | hoch | F4 S9 (Lookup nach Schlüssel, neue GUIDs), Test mit zwei provisionierten Mandanten, ID-Umschlüsselung beim Import |
| R22 | Nummernkreise (Buchungs-/Quittungsnummern) verlieren Lückenlosigkeit durch Nebenläufigkeit | niedrig | hoch (steuerlich) | Unique-Index mit `tenant_id`, Nebenläufigkeitstests (F6 S7), ggf. Sequenz je Mandant/Jahr |
| R23 | Versionsdrift zwischen Kernpaket, Hosts und Datenbankschema (TenantHost und PlatformHost nutzen verschiedene `UniVerein.DAL`-Versionen) | mittel | hoch | Eine Variable `UniVereinCoreVersion`, CI-Prüfung, Deployment-Reihenfolge (erst Migration, dann TenantHost), Kompatibilitätsfenster (F12) |
| R24 | Öffentliche Paketoberfläche wird zur Dauerlast (jede Änderung ein Bruch für das Cloud-Repo und Dritte) | mittel | mittel | Standardmäßig `internal`, kleine Verträge, `PublicApiAnalyzers`, SemVer, Nightly-Build des Cloud-Repos gegen Kern-`main` |
| R25 | Prozess mit Rechten über alle Mandanten wird öffentlich erreichbar | niedrig | **kritisch** | PlatformHost getrennt (Hostname, Netz, Zugangsdaten), kein `platform_worker` im TenantHost, Test in der CI (F7 S9) |

---

## 8. Aufwandsschätzung und Reihenfolge

Grobe Schätzung für eine erfahrene Einzelperson in Vollzeit-Wochen, **Unsicherheit ±40 %**. Die Zahlen sind eine Orientierung, kein Versprechen. Gegenüber Revision 1 wächst F4 stark
(gemeinsame Datenbank), F6/F10/F11 wachsen moderat (RLS, Mandanten-Paket, Belege), F8/F12 schrumpfen (keine Datenbank je Mandant).

| Feature | Inhalt | Wochen |
|---|---|---|
| F0 | Vorbereitung, EF-10-Upgrade, Inventar | 1,5 |
| F1 | Edition/Capabilities | 1 |
| F2 | Infrastruktur-Abstraktionen inkl. Beleg-Metadaten | 2 |
| F3 | ASP.NET Core Identity | 4 bis 5 |
| F4 | Mandantenfähiges Schema (`tenant_id`, Filter, Wächter, Seeds) | 5 bis 6 |
| F5 | Kernbibliothek, Hosting-API, NuGet-Pakete (Sichtbarkeit, Signierung, Feeds) | 3 bis 4 |
| F6 | Mandanten-Sicherheit (RLS-Support, Isolationstests) | 3 |
| **Summe Kern** | | **≈ 20 bis 24** |
| F7 | Repo, Pakete, Katalog, Rollen/RLS-Bootstrap, zwei Hosts | 3 |
| F8 | Provisioning/Lifecycle | 2 |
| F9 | Plattform-Identität | 2 |
| F10 | Backup, Mandanten-Paket, Einzelrestore | 3,5 |
| F11 | Belege, Speicher, Verschlüsselung | 2,5 |
| F12 | Schemamigrationen im Betrieb | 1,5 |
| F13 | Konsole/Onboarding/Branding | 4 |
| F14 | Pläne/Billing | 3 |
| F15 | Betrieb/Skalierung/HA | 3 |
| F16 | Recht/Compliance (parallel, mit externer Beratung) | 2 (eigene Zeit) |
| F17 | Bestandsdaten-Migration | 2 |
| F18 | Rollout | 2 |
| **Summe Cloud** | | **≈ 29 bis 33** |

**Kürzester Weg zum ersten zahlenden Kunden:** F0 ⇒ F1 ⇒ F2 ⇒ F3 ⇒ Silo-Skript (≈ 10 bis 11 Wochen), parallel F4 bis F6. Die Silo-Kunden werden später per F17 in die gemeinsame Datenbank überführt.
**Kürzester Weg zum echten Mehrmandanten-Pilot:** F0 bis F6, F7, F8, F9, F10, F11 (nur gewählter Speicher), minimale F13 (≈ 37 bis 42 Wochen). F12 bis F15 vor allgemeinem Start.

---

## 9. Offene Entscheidungen

| # | Frage | Empfehlung | Bis wann |
|---|---|---|---|
| E1 | Mandantenstrategie | **Entschieden (Vorgabe): eine gemeinsame Datenbank** (ADR-2, Variante C), Silo (A) nur als Übergang | erledigt |
| E2 | Silo-Zwischenschritt gewünscht (früher Marktstart)? | Ja, wenn ein konkreter Pilotkunde existiert; sonst überspringen | nach F1 |
| E3 | Benutzer mandantenlokal oder globales Konto? | Mandantenlokal, später OIDC | vor F3 |
| E4 | Rollen weiter als Einzel-Spalte oder echte Identity-Rollen/Mehrfachrollen? | Spalte, Rollen erst bei Bedarf | vor F3 S9 |
| E5 | Login per Benutzername weiter, oder E-Mail-Pflicht (wegen Reset)? | Benutzername bleibt, E-Mail für Reset empfohlen/für Einladung nötig | vor F3 S8 |
| E6 | JWT im Cookie/Bearer behalten oder Identity-Cookie? | JWT behalten (API-Clients) | vor F3 |
| E7 | Lizenzstrategie (Apache-2.0 beibehalten, CLA/DCO, Marke)? | Apache-2.0 + DCO/CLA + Markenanmeldung | vor F5 |
| E8 | Hosting-Plattform (Kubernetes, Docker Swarm, VM + Compose)? | Start einfach (VMs + Compose + Managed-Postgres), Kubernetes erst bei Bedarf | vor F7 |
| E9 | Managed-Postgres (Dienstleister) oder selbst betrieben? | Dienstleister mit PITR, EU-Region; verringert Betriebsrisiko | vor F10 |
| E10 | Objektspeicher/KMS-Anbieter (EU) | S3-kompatibel EU, KMS/Vault | vor F11 |
| E11 | Zahlungsanbieter | Stripe oder Mollie (SEPA-Lastschrift für Vereine wichtig) | vor F14 |
| E12 | Selbstregistrierung neuer Vereine oder nur manuell? | Anfangs manuell durch Superuser | vor F13 |
| E13 | Datenexport für Mandanten: Antragsprozess oder Self-Service? | Antrag über Plattform (A2 bleibt gewahrt), erzeugt aus dem Mandanten-Paket | vor F10 |
| E14 | Eigene Domains pro Verein im ersten Release? | Später (Subdomain reicht für den Start) | vor F13 |
| E15 | Preismodell (nach Mitgliedern, flat, Funktionen) | nach Mitgliederzahl gestaffelt, einfaches Modell | vor F14 |
| E16 | Belege: in der Datenbank (O3), im Objektspeicher (O2) oder erst Datenbank, später Objektspeicher? | O2 für Dauerbetrieb; O3 (`DbFileStorage`) ist ebenfalls vertretbar, wenn „alles in einer Datenbank“ bewusst auch Belege meint, mit Blick auf Backup-Größe (ADR-10). `IFileStorage` hält beides offen | vor F2 S1 |
| E17 | Row Level Security im Managed-Betrieb verpflichtend? | Ja, ab dem ersten Pilot (fail closed); Standalone ohne RLS | vor F6 |
| E18 | Zusammengesetzte Fremdschlüssel `(tenant_id, …)` für die wichtigsten Beziehungen? | Ja für Mitglieder/Beiträge/Belege/Einnahmen und deren Kategorien (F6 S8) | vor F6 |
| E19 | Shard-Ausweichoption im Katalog von Anfang an vorsehen? | Ja, nur als Spalte `Shard` mit Wert `main`; Umsetzung erst bei Bedarf (F15 S6) | vor F7 |
| E20 | Aufbewahrungsfrist für Belege und Verhalten bei Mandantenlöschung | Rechtlich klären (Steuerberatung/Jurist), technisch konfigurierbar (ADR-10, F8 S6) | vor F8 |
| E21 | Feed für die offenen und die privaten Pakete | Offene Pakete auf nuget.org (Präfix reservieren), private auf dem Feed, den ihr ohnehin nutzt (GitHub Packages oder Gitea-Registry) | vor F5 S6 |
| E22 | Eigenes Kundenportal oder Portal des Zahlungsanbieters plus `/cloud/account`? | Portal des Anbieters plus tenant-seitige Zusatz-APIs; eigene Kunden-App erst bei Bedarf | vor F13 |
| E23 | PlatformHost von Anfang an getrennt vom TenantHost? | Ja (Sicherheitsargument ADR-11); der Worker kann zunächst im PlatformHost laufen | vor F7 |

---

## 10. Anhang

### 10.1 Inventar der Mandanten-Annahmen (zu pflegen in F0 S2)

| Kategorie | Fundstelle | Maßnahme (Feature) |
|---|---|---|
| Singleton-Tabelle | `CreditorConfigs`, `WebPageConfigs`, `MailSettings`, `CalendarSettings`, `LinkSettings` | je Mandant eine Zeile: partieller Unique-Index `(tenant_id) WHERE deleted_at IS NULL` (F4 S3); Seeds je Mandant (F8) |
| Feste GUIDs | `Program.cs`: `AdminUserId`, `ContributionPlanDefaultId`, `MemberCategories*`; genutzt in `MembersController`, `MailController`, `ImportController`, `DefaultDataSeeder`, `DemoDataService`, `frontend/e2e/BackendClient.ts` | Lookup nach Schlüssel statt GUID, neue GUIDs je Mandant (F4 S9) |
| Globale Konfiguration | `Jwt:*`, `CRYPTO_KEY`, `HMAC_KEY`, `TwoFactor:Issuer`, `Cors:*`, `RateLimiting:*`, `RECEIPT_STORAGE_PATH`, `ConnectionStrings:*`, `Version`, `Demo:Enabled` | `IKeyProvider`, `IFileStorage`, Configurator, `IFeatureGate` (F1, F2, F4) |
| Hintergrunddienste | Contribution, Firmware, PendingSelfEnrollmentCleanup, CalendarMail, CalendarReminder, DemoReset | je Mandant iterieren (F4 S3) |
| In-Memory | `LoginAttemptTracker`, `AccountLockoutTracker`, `CalendarMailQueue` | Mandantenschlüssel, später verteilter Speicher (F4 S4, F15 S4) |
| SignalR | `EmailProgressHub`, `MailService` (`Clients.Client`) | Mandantenbindung der Verbindung (F4 S5) |
| Dateien | `ReceiptService`, `BackupService` (`/tmp/restore*.sql|zip`) | `IFileStorage`, Backup entfällt in Managed (F2, F10) |
| Prozessaufrufe | `pg_dump`, `psql` | nur Standalone (F1, F2 S2) |
| `IgnoreQueryFilters()` | 13 Stellen (siehe 1.4) | benannte Filter `SoftDelete` (F4 S5), Analyzer-Verbot ohne Namen |
| `Find`/`FindAsync` (umgehen globale Filter) | u. a. `UsersController`, `CreditorConfigController`, `WebPageConfigController`, `LinkController` (vollständige Liste in F0 S2) | ersetzen durch `FirstOrDefaultAsync` (F4 S5), Analyzer-Verbot |
| Raw SQL / `ExecuteSql*` | Liste in F0 S2 | Allowlist, RLS als zweite Sperre (F4 S5, F6 S5) |
| Eindeutige Nummernkreise | `BookingNumbers`, `PaymentAcknowledgements`, `BookingNumberService` (`MAX+1`, 3 Versuche) | Unique-Index mit `tenant_id`, Nebenläufigkeitstests (F4 S3, F6 S7) |
| Belege | `ReceiptService`, `ReceiptFileEntity`, `ReceiptsController`, `BackupService` | `IFileStorage`, Metadaten, Aufbewahrung, Mandanten-Paket (F2 S1, F11, ADR-10) |
| Öffentliche Endpunkte | Self-Enrollment, Public-Calendar, Kalender-Feed, Web-Page-Config, Login | Host-basierte Mandantenerkennung (F6 S4, F7 S3) |
| Rate-Limits | `Startup.cs` (IP-Partition) | `IRateLimitKeyProvider` (F4 S7) |
| Seeder | `DefaultDataSeeder` (`admin123`) | aufteilen (F2 S5) |
| Startmigration | `Program.cs` (`Database.Migrate()`) | `ITenantMigrationRunner` (F2 S6, F12) |
| Altwerkzeug | `UniVerein.DbMigrator` (MariaDB) | unverändert, später entfernen (F17 S3) |
| Docker | `backend/Dockerfile` (`postgresql-client-17`), Compose `db-backup`, nginx `/api/backup/restore` 10 GB | Managed-Image ohne Clientwerkzeuge; eigener Proxy (F7 S5, F10 S7) |

### 10.2 Edition-Matrix (Soll)

| Capability | Standalone | Demo | Managed |
|---|---|---|---|
| Backup/Restore-Endpunkte | an (nur ADMIN) | aus (403 `DEMO_MODE_DISABLED`) | **nicht gemappt** |
| Versionsprüfung/„Neue Version“-Mail | an | aus | aus |
| Benutzer anlegen/verwalten | ADMIN | ADMIN | ADMIN (mit Limit aus Entitlements) |
| 2FA | an | aus | an (optional erzwingbar je Mandant) |
| Passwort-Reset per E-Mail | an, wenn Mail konfiguriert | aus | an (Plattform-Versand als Rückfall) |
| Mandanten anlegen/verwalten | – | – | nur Plattform-Superuser (nicht im Mandanten) |
| Datenbank | eine je Installation, kein RLS | wird bei Reset geleert | **eine gemeinsame**, `tenant_id` + RLS (fail closed) |
| Mandanten-Paket (Export/Import/Löschen/Verschieben) | – | – | nur Plattform-Worker (Rolle `platform_worker`) |
| `PublicBaseUrl` frei einstellbar | ja | ja | nein (aus Host abgeleitet) |
| Dateispeicher (Belege) | lokal | lokal | Objektspeicher oder Datenbank (E16) |
| Schlüssel | aus Umgebung | aus Umgebung | je Mandant (KMS) |

### 10.3 Review-Checkliste je Stufe

* [ ] Testsuite grün (Standalone, SQLite) und Contract-Tests (falls betroffen)
* [ ] Keine neuen statischen, veränderlichen Zustände
* [ ] Keine neuen `IgnoreQueryFilters()` ohne Namen, kein `Find`/`FindAsync`, kein Raw SQL ohne Begründung
* [ ] Neue Tabelle klassifiziert (`ITenantEntity` oder `[GlobalEntity]`), `tenant_id` führend in Indizes, Unique-Indizes mit `tenant_id`
* [ ] Migration sperrarm (große Tabellen: `CONCURRENTLY`, Backfill in Batches), mit Expand/Contract-Regel vereinbar
* [ ] Neue Datei-/Belegfunktion nur über `IFileStorage`, mit SHA-256 und Mandantenbezug
* [ ] Kein Verweis auf Cloud-Code; Verträge in `Abstractions`
* [ ] Migration additiv (Expand) oder ausdrücklich als Contract markiert (frühestens zwei Releases nach Expand)
* [ ] `CHANGELOG.md` mit Ticketschlüssel, Bruchstellen fett
* [ ] Standalone-Update getestet (alte Version ⇒ neue Version, Compose-Update-Pfad)
* [ ] Logging ohne Geheimnisse/Mandanteninhalte
* [ ] Dokumentation aktualisiert (`docs/`)
* [ ] Eine Typ-pro-Datei-Regel eingehalten, keine Records

### 10.4 Glossar

* **Mandant (Tenant):** ein Verein mit eigenem, isoliertem Datenbestand.
* **Control Plane:** geschlossene Verwaltungsebene (Katalog, Provisioning, Billing, Superuser).
* **Data Plane:** die Mandanten-Anwendung (Kern + Cloud-Host), die Vereinsdaten verarbeitet.
* **Edition:** Betriebsmodus (`Standalone`, `Demo`, `Managed`).
* **Capability:** einzelne Funktion, die je Edition an/aus ist.
* **Entitlement:** vertraglich/planbezogen erlaubte Menge oder Funktion eines Mandanten.
* **Expand/Contract:** Migrationsmuster: erst additiv erweitern, später (nach einem Release) Altes entfernen.
* **Crypto-Shredding:** Löschen eines Mandantenschlüssels macht alle verschlüsselten Kopien (auch Backups) unlesbar.
* **Silo:** eigene App- und Datenbank-Instanz je Kunde.
* **DEK/KEK:** Datenschlüssel / Schlüsselverschlüsselungsschlüssel (Envelope Encryption).
* **RLS (Row Level Security):** PostgreSQL-Funktion, die Zeilen pro Sitzungsvariable (`app.tenant_id`) filtert, unabhängig vom Anwendungscode.
* **Mandanten-Paket:** exportierbare, versionierte Gesamtheit aller Daten und Belege eines Mandanten (NDJSON + Manifest + Dateien).
* **Shard:** eigene Datenbank gleicher Struktur für eine Gruppe von Mandanten; ein Mandant liegt in genau einer Shard.
* **Blast Radius:** Umfang der Auswirkungen eines Fehlers oder Ausfalls (hier: alle Mandanten einer Datenbank).
