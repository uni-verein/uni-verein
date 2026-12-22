using System;
using System.Globalization;
using System.Net;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.Services.Calendar;

namespace UniVerein.Api.Services.Accounts;

public static class PasswordResetMailBuilder
{
    public static EmailRequest Build(string clubName, string username, string link, TimeSpan lifetime)
    {
        string club = WebUtility.HtmlEncode(clubName);
        string user = WebUtility.HtmlEncode(username);
        string minutes = Math.Max(1, (int)Math.Round(lifetime.TotalMinutes)).ToString(CultureInfo.InvariantCulture);

        string body = CalendarMailBuilder.Wrap("🔑 Passwort zurücksetzen / Reset your password", $"""
            <h3>🇩🇪 Deutsch</h3>
            <p>Für dein Konto <strong>{user}</strong> bei <strong>{club}</strong> wurde ein neues Passwort angefordert.</p>
            {CalendarMailBuilder.LinkHtml(link, "Neues Passwort festlegen")}
            <p>Der Link ist {minutes} Minuten gültig und kann nur einmal verwendet werden. Danach musst du dich überall neu anmelden. Die Zwei-Faktor-Anmeldung bleibt aktiv.</p>
            <p><strong>Das warst nicht du?</strong> Dann ignoriere diese Mail, dein Passwort bleibt unverändert.</p>
            <hr/>
            <h3>🇬🇧 English</h3>
            <p>A new password was requested for your account <strong>{user}</strong> at <strong>{club}</strong>.</p>
            {CalendarMailBuilder.LinkHtml(link, "Choose a new password")}
            <p>The link is valid for {minutes} minutes and can be used once. Afterwards you have to log in again everywhere. Two-factor authentication stays active.</p>
            <p><strong>Wasn't you?</strong> Ignore this mail, your password stays unchanged.</p>
            """);

        return new EmailRequest
        {
            Subject = "🔑 Passwort zurücksetzen / Reset your password",
            HtmlBody = body
        };
    }
}
