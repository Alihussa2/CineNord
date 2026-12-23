using System.Net.Mail;
using System.Text.RegularExpressions;

namespace CineNord.GraphQL.Validation;

// Server-side validering af alt brugerinput.
// XSS: tekst der indeholder HTML-tags (fx <script>) afvises, saa der aldrig gemmes HTML,
// som en klient senere kunne komme til at vise. "<3" og "5 > 4" er stadig tilladt.
public static partial class InputValidator
{
    [GeneratedRegex(@"<\s*/?\s*[a-zA-Z!?]")]
    private static partial Regex HtmlTag();

    public static string RequiredText(string? value, string field, int maxLength)
    {
        var v = value?.Trim() ?? "";
        if (v.Length == 0) throw Invalid($"{field} skal udfyldes.");
        return CheckText(v, field, maxLength);
    }

    public static string? OptionalText(string? value, string field, int maxLength)
    {
        var v = value?.Trim();
        return string.IsNullOrEmpty(v) ? null : CheckText(v, field, maxLength);
    }

    public static string Email(string? value)
    {
        var v = RequiredText(value, "email", 254);
        if (!MailAddress.TryCreate(v, out var addr) || addr.Address != v || !v.Contains('.'))
            throw Invalid("email er ikke en gyldig e-mailadresse.");
        return v.ToLowerInvariant();
    }

    public static short Rating(int value, string field = "rating") =>
        value is >= 1 and <= 5 ? (short)value : throw Invalid($"{field} skal være mellem 1 og 5.");

    public static (int Skip, int Take) Paging(int skip, int take)
    {
        if (skip < 0) throw Invalid("skip må ikke være negativ.");
        if (take is < 1 or > 50) throw Invalid("take skal være mellem 1 og 50.");
        return (skip, take);
    }

    private static string CheckText(string v, string field, int maxLength)
    {
        if (v.Length > maxLength) throw Invalid($"{field} må højst være {maxLength} tegn.");
        if (HtmlTag().IsMatch(v)) throw Invalid($"{field} må ikke indeholde HTML.");
        return v;
    }

    public static GraphQLException Invalid(string message) =>
        new(ErrorBuilder.New().SetMessage(message).SetCode("VALIDATION_ERROR").Build());
}
