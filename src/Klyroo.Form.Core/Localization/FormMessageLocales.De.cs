using System.Globalization;

namespace Klyroo.Form;

public static partial class FormMessageLocales
{
    /// <summary>Deutsch (de). Reviewed.</summary>
    public static FormMessages De { get; } = new()
    {
        Required = "Dieses Feld ist erforderlich",
        MinValue = n => $"Der Wert muss mindestens {Digits(n, ",")} betragen",
        MaxValue = n => $"Der Wert darf höchstens {Digits(n, ",")} betragen",
        MaxLength = n => $"Höchstens {Number(n, ",")} Zeichen erlaubt",
        DateRangeOrder = "Das Enddatum darf nicht vor dem Startdatum liegen",
        FileTooLarge = (name, size) => $"{name} ist größer als {size}",
        FileTypeNotAllowed = (name, accept) => $"{name} hat keinen zulässigen Dateityp ({accept})",
        SingleFileOnly = "Wählen Sie nur eine Datei aus",
        TooManyFiles = n => n == 1 ? "Wählen Sie höchstens 1 Datei aus" : $"Wählen Sie höchstens {n} Dateien aus",
        FilesTooLarge = size => $"Die Dateien sind zusammen größer als {size}",
        WholeNumber = "Geben Sie eine ganze Zahl ein",
        NumberOutOfRange = (min, max) => $"Geben Sie eine Zahl zwischen {Digits(min, ",")} und {Digits(max, ",")} ein",
        InvalidIdentifier = "Geben Sie eine gültige Kennung ein",
        InvalidValue = "Geben Sie einen gültigen Wert ein",
        MinLength = n => $"Mindestens {n} Zeichen erforderlich",
        MinItems = n => n == 1 ? "Mindestens 1 Eintrag erforderlich" : $"Mindestens {n} Einträge erforderlich",
        MaxItems = n => n == 1 ? "Höchstens 1 Eintrag erlaubt" : $"Höchstens {n} Einträge erlaubt",
        GreaterThan = n => $"Der Wert muss größer als {Digits(n, ",")} sein",
        LessThan = n => $"Der Wert muss kleiner als {Digits(n, ",")} sein",
        InvalidFormat = "Dieser Wert hat nicht das erwartete Format",
        InvalidEmail = "Geben Sie eine gültige E-Mail-Adresse ein",
        InvalidPhone = "Geben Sie eine gültige Telefonnummer ein",
        InvalidUrl = "Geben Sie eine vollständige Webadresse ein, zum Beispiel https://example.com",
        InvalidCreditCard = "Geben Sie eine gültige Kartennummer ein",
        MustMatch = name => $"Muss mit „{name}“ übereinstimmen",
        FileSize = bytes => FormFileValue.FormatSize(bytes, ",", ["B", "KB", "MB", "GB", "TB"]),
    };
}
