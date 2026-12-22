using System;
using System.Globalization;
using System.Net;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.Services.Calendar;

namespace UniVerein.Api.Services.Accounts;

public static class UserInvitationMailBuilder
{
    public static EmailRequest Build(string clubName, string link, DateTimeOffset expiresAt)
    {
        string club = WebUtility.HtmlEncode(clubName);
        string until = WebUtility.HtmlEncode(expiresAt.UtcDateTime.ToString("dd.MM.yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture));

        string body = CalendarMailBuilder.Wrap("👋 Einladung / Invitation", $"""
            <h3>🇩🇪 Deutsch</h3>
            <p>Du wurdest zur Vereinsverwaltung von <strong>{club}</strong> eingeladen. Beim Annehmen wählst du deinen Benutzernamen und dein Passwort.</p>
            {CalendarMailBuilder.LinkHtml(link, "Einladung annehmen und Konto einrichten")}
            <p>Der Link ist bis {until} gültig und kann nur einmal verwendet werden. Danach kannst du in den Profileinstellungen die Zwei-Faktor-Anmeldung aktivieren.</p>
            <hr/>
            <h3>🇬🇧 English</h3>
            <p>You have been invited to the club management of <strong>{club}</strong>. When you accept, you choose your user name and your password.</p>
            {CalendarMailBuilder.LinkHtml(link, "Accept the invitation and set up your account")}
            <p>The link is valid until {until} and can be used once. Afterwards you can enable two-factor authentication in your profile settings.</p>
            """);

        return new EmailRequest
        {
            Subject = $"👋 Einladung / Invitation – {clubName}",
            HtmlBody = body
        };
    }
}
