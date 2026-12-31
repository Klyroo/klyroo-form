using System.Globalization;

namespace Klyroo.Form;

public static partial class FormMessageLocales
{
    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>Español (es). Needs review.</summary>
    public static FormMessages Es { get; } = new()
    {
        Required = "Este campo es obligatorio",
        MinValue = n => $"El valor debe ser al menos {Number(n, ",")}",
        MaxValue = n => $"El valor debe ser como máximo {Number(n, ",")}",
        MaxLength = n => $"Debe tener como máximo {Number(n, ",")} caracteres",
        DateRangeOrder = "La fecha de fin no puede ser anterior a la fecha de inicio",
        FileTooLarge = (name, size) => $"{name} supera {size}",
        FileTypeNotAllowed = (name, accept) => $"{name} no es de un tipo admitido ({accept})",
        SingleFileOnly = "Elige un solo archivo",
        TooManyFiles = n => n == 1 ? "Elige como máximo 1 archivo" : $"Elige como máximo {n} archivos",
        FilesTooLarge = size => $"Los archivos superan {size} en total",
        WholeNumber = "Introduce un número entero",
        NumberOutOfRange = (min, max) => $"Introduce un número entre {Digits(min, ",")} y {Digits(max, ",")}",
        InvalidIdentifier = "Introduce un identificador válido",
        InvalidValue = "Introduce un valor válido",
        MinLength = n => n == 1 ? "Debe tener al menos 1 carácter" : $"Debe tener al menos {n} caracteres",
        MinItems = n => n == 1 ? "Se necesita al menos 1 elemento" : $"Se necesitan al menos {n} elementos",
        MaxItems = n => n == 1 ? "Se permite como máximo 1 elemento" : $"Se permiten como máximo {n} elementos",
        GreaterThan = n => $"El valor debe ser mayor que {Digits(n, ",")}",
        LessThan = n => $"El valor debe ser menor que {Digits(n, ",")}",
        InvalidFormat = "Este valor no tiene el formato esperado",
        InvalidEmail = "Introduce una dirección de correo electrónico válida",
        InvalidPhone = "Introduce un número de teléfono válido",
        InvalidUrl = "Introduce una dirección web completa, por ejemplo https://example.com",
        InvalidCreditCard = "Introduce un número de tarjeta válido",
        MustMatch = name => $"Debe coincidir con «{name}»",
        FileSize = bytes => FormFileValue.FormatSize(bytes, ",", ["B", "KB", "MB", "GB", "TB"]),
    };
}
