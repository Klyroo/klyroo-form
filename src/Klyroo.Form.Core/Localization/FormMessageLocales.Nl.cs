using System.Globalization;

namespace Klyroo.Form;

public static partial class FormMessageLocales
{
    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>Nederlands (nl). Needs review.</summary>
    public static FormMessages Nl { get; } = new()
    {
        Required = "Dit veld is verplicht",
        MinValue = n => $"De waarde moet minstens {Number(n, ",")} zijn",
        MaxValue = n => $"De waarde mag hoogstens {Number(n, ",")} zijn",
        MaxLength = n => $"Maximaal {Number(n, ",")} tekens",
        DateRangeOrder = "De einddatum mag niet vóór de startdatum liggen",
        FileTooLarge = (name, size) => $"{name} is groter dan {size}",
        FileTypeNotAllowed = (name, accept) => $"{name} is geen toegestaan type ({accept})",
        SingleFileOnly = "Kies slechts één bestand",
        TooManyFiles = n => n == 1 ? "Kies hoogstens 1 bestand" : $"Kies hoogstens {n} bestanden",
        FilesTooLarge = size => $"De bestanden zijn samen groter dan {size}",
        WholeNumber = "Voer een geheel getal in",
        NumberOutOfRange = (min, max) => $"Voer een getal in tussen {Digits(min, ",")} en {Digits(max, ",")}",
        InvalidIdentifier = "Voer een geldige id in",
        InvalidValue = "Voer een geldige waarde in",
        MinLength = n => n == 1 ? "Minimaal 1 teken" : $"Minimaal {n} tekens",
        MinItems = n => n == 1 ? "Minstens 1 item nodig" : $"Minstens {n} items nodig",
        MaxItems = n => n == 1 ? "Hoogstens 1 item toegestaan" : $"Hoogstens {n} items toegestaan",
        GreaterThan = n => $"De waarde moet groter zijn dan {Digits(n, ",")}",
        LessThan = n => $"De waarde moet kleiner zijn dan {Digits(n, ",")}",
        InvalidFormat = "Deze waarde heeft niet de verwachte notatie",
        InvalidEmail = "Voer een geldig e-mailadres in",
        InvalidPhone = "Voer een geldig telefoonnummer in",
        InvalidUrl = "Voer een volledig webadres in, bijvoorbeeld https://example.com",
        InvalidCreditCard = "Voer een geldig kaartnummer in",
        MustMatch = name => $"Moet gelijk zijn aan ‘{name}’",
        FileSize = bytes => FormFileValue.FormatSize(bytes, ",", ["B", "KB", "MB", "GB", "TB"]),
    };
}
