using System.Globalization;

namespace Klyroo.Form;

public static partial class FormMessageLocales
{
    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>Italiano (it). Needs review.</summary>
    public static FormMessages It { get; } = new()
    {
        Required = "Questo campo è obbligatorio",
        MinValue = n => $"Il valore deve essere almeno {Digits(n, ",")}",
        MaxValue = n => $"Il valore deve essere al massimo {Digits(n, ",")}",
        MaxLength = n => $"Al massimo {Number(n, ",")} caratteri",
        DateRangeOrder = "La data di fine non può precedere la data di inizio",
        FileTooLarge = (name, size) => $"{name} supera {size}",
        FileTypeNotAllowed = (name, accept) => $"{name} non è di un tipo accettato ({accept})",
        SingleFileOnly = "Scegli un solo file",
        TooManyFiles = n => n == 1 ? "Scegli al massimo 1 file" : $"Scegli al massimo {n} file",
        FilesTooLarge = size => $"I file superano {size} in totale",
        WholeNumber = "Inserisci un numero intero",
        NumberOutOfRange = (min, max) => $"Inserisci un numero compreso tra {Digits(min, ",")} e {Digits(max, ",")}",
        InvalidIdentifier = "Inserisci un identificatore valido",
        InvalidValue = "Inserisci un valore valido",
        MinLength = n => n == 1 ? "Almeno 1 carattere" : $"Almeno {n} caratteri",
        MinItems = n => n == 1 ? "Serve almeno 1 elemento" : $"Servono almeno {n} elementi",
        MaxItems = n => n == 1 ? "Al massimo 1 elemento" : $"Al massimo {n} elementi",
        GreaterThan = n => $"Il valore deve essere maggiore di {Digits(n, ",")}",
        LessThan = n => $"Il valore deve essere minore di {Digits(n, ",")}",
        InvalidFormat = "Questo valore non ha il formato previsto",
        InvalidEmail = "Inserisci un indirizzo e-mail valido",
        InvalidPhone = "Inserisci un numero di telefono valido",
        InvalidUrl = "Inserisci un indirizzo web completo, ad esempio https://example.com",
        InvalidCreditCard = "Inserisci un numero di carta valido",
        MustMatch = name => $"Deve coincidere con «{name}»",
        FileSize = bytes => FormFileValue.FormatSize(bytes, ",", ["B", "KB", "MB", "GB", "TB"]),
    };
}
