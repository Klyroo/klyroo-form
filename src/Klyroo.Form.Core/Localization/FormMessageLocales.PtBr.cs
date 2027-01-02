using System.Globalization;

namespace Klyroo.Form;

public static partial class FormMessageLocales
{
    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>Português (Brasil) (pt-BR). Needs review.</summary>
    public static FormMessages PtBr { get; } = new()
    {
        Required = "Este campo é obrigatório",
        MinValue = n => $"O valor deve ser no mínimo {Digits(n, ",")}",
        MaxValue = n => $"O valor deve ser no máximo {Digits(n, ",")}",
        MaxLength = n => $"No máximo {Number(n, ",")} caracteres",
        DateRangeOrder = "A data de término não pode ser anterior à data de início",
        FileTooLarge = (name, size) => $"{name} excede {size}",
        FileTypeNotAllowed = (name, accept) => $"{name} não é de um tipo aceito ({accept})",
        SingleFileOnly = "Escolha apenas um arquivo",
        TooManyFiles = n => n == 1 ? "Escolha no máximo 1 arquivo" : $"Escolha no máximo {n} arquivos",
        FilesTooLarge = size => $"Os arquivos excedem {size} no total",
        WholeNumber = "Digite um número inteiro",
        NumberOutOfRange = (min, max) => $"Digite um número entre {Digits(min, ",")} e {Digits(max, ",")}",
        InvalidIdentifier = "Digite um identificador válido",
        InvalidValue = "Digite um valor válido",
        MinLength = n => n == 1 ? "No mínimo 1 caractere" : $"No mínimo {n} caracteres",
        MinItems = n => n == 1 ? "É necessário pelo menos 1 item" : $"São necessários pelo menos {n} itens",
        MaxItems = n => n == 1 ? "No máximo 1 item" : $"No máximo {n} itens",
        GreaterThan = n => $"O valor deve ser maior que {Digits(n, ",")}",
        LessThan = n => $"O valor deve ser menor que {Digits(n, ",")}",
        InvalidFormat = "Este valor não tem o formato esperado",
        InvalidEmail = "Digite um endereço de e-mail válido",
        InvalidPhone = "Digite um número de telefone válido",
        InvalidUrl = "Digite um endereço web completo, por exemplo https://example.com",
        InvalidCreditCard = "Digite um número de cartão válido",
        MustMatch = name => $"Deve ser igual a “{name}”",
        FileSize = bytes => FormFileValue.FormatSize(bytes, ",", ["B", "KB", "MB", "GB", "TB"]),
    };
}
