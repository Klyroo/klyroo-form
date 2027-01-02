using System.Globalization;

namespace Klyroo.Form;

public static partial class FormMessageLocales
{
    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>Português (pt). Needs review.</summary>
    public static FormMessages Pt { get; } = new()
    {
        Required = "Este campo é obrigatório",
        MinValue = n => $"O valor deve ser no mínimo {Digits(n, ",")}",
        MaxValue = n => $"O valor deve ser no máximo {Digits(n, ",")}",
        MaxLength = n => $"No máximo {Number(n, ",")} caracteres",
        DateRangeOrder = "A data de fim não pode ser anterior à data de início",
        FileTooLarge = (name, size) => $"{name} excede {size}",
        FileTypeNotAllowed = (name, accept) => $"{name} não é de um tipo aceite ({accept})",
        SingleFileOnly = "Escolha apenas um ficheiro",
        TooManyFiles = n => n == 1 ? "Escolha no máximo 1 ficheiro" : $"Escolha no máximo {n} ficheiros",
        FilesTooLarge = size => $"Os ficheiros excedem {size} no total",
        WholeNumber = "Introduza um número inteiro",
        NumberOutOfRange = (min, max) => $"Introduza um número entre {Digits(min, ",")} e {Digits(max, ",")}",
        InvalidIdentifier = "Introduza um identificador válido",
        InvalidValue = "Introduza um valor válido",
        MinLength = n => n == 1 ? "No mínimo 1 carácter" : $"No mínimo {n} caracteres",
        MinItems = n => n == 1 ? "É necessário pelo menos 1 elemento" : $"São necessários pelo menos {n} elementos",
        MaxItems = n => n == 1 ? "No máximo 1 elemento" : $"No máximo {n} elementos",
        GreaterThan = n => $"O valor deve ser maior do que {Digits(n, ",")}",
        LessThan = n => $"O valor deve ser menor do que {Digits(n, ",")}",
        InvalidFormat = "Este valor não tem o formato esperado",
        InvalidEmail = "Introduza um endereço de e-mail válido",
        InvalidPhone = "Introduza um número de telefone válido",
        InvalidUrl = "Introduza um endereço web completo, por exemplo https://example.com",
        InvalidCreditCard = "Introduza um número de cartão válido",
        MustMatch = name => $"Tem de ser igual a «{name}»",
        FileSize = bytes => FormFileValue.FormatSize(bytes, ",", ["B", "KB", "MB", "GB", "TB"]),
    };
}
