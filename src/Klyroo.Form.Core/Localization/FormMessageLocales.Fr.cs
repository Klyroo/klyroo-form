using System.Globalization;

namespace Klyroo.Form;

public static partial class FormMessageLocales
{
    /// <summary>Français (fr). Reviewed.</summary>
    public static FormMessages Fr { get; } = new()
    {
        Required = "Ce champ est obligatoire",
        MinValue = n => $"La valeur doit être supérieure ou égale à {Number(n, ",")}",
        MaxValue = n => $"La valeur doit être inférieure ou égale à {Number(n, ",")}",
        MaxLength = n => $"{Number(n, ",")} caractères au maximum",
        DateRangeOrder = "La date de fin ne peut pas précéder la date de début",
        FileTooLarge = (name, size) => $"{name} dépasse {size}",
        FileTypeNotAllowed = (name, accept) => $"{name} n’est pas d’un type accepté ({accept})",
        SingleFileOnly = "Choisissez un seul fichier",
        TooManyFiles = n => n == 1 ? "Choisissez au plus 1 fichier" : $"Choisissez au plus {n} fichiers",
        FilesTooLarge = size => $"Les fichiers dépassent {size} au total",
        WholeNumber = "Saisissez un nombre entier",
        NumberOutOfRange = (min, max) => $"Saisissez un nombre compris entre {Digits(min, ",")} et {Digits(max, ",")}",
        InvalidIdentifier = "Saisissez un identifiant valide",
        InvalidValue = "Saisissez une valeur valide",
        MinLength = n => n == 1 ? "1 caractère au minimum" : $"{n} caractères au minimum",
        MinItems = n => n == 1 ? "Au moins 1 élément est nécessaire" : $"Au moins {n} éléments sont nécessaires",
        MaxItems = n => n == 1 ? "1 élément au maximum" : $"{n} éléments au maximum",
        GreaterThan = n => $"La valeur doit être strictement supérieure à {Digits(n, ",")}",
        LessThan = n => $"La valeur doit être strictement inférieure à {Digits(n, ",")}",
        InvalidFormat = "Cette valeur n’a pas le format attendu",
        InvalidEmail = "Saisissez une adresse e-mail valide",
        InvalidPhone = "Saisissez un numéro de téléphone valide",
        InvalidUrl = "Saisissez une adresse web complète, par exemple https://example.com",
        InvalidCreditCard = "Saisissez un numéro de carte valide",
        MustMatch = name => $"Doit être identique à « {name} »",
        FileSize = bytes => FormFileValue.FormatSize(bytes, ",", ["o", "Ko", "Mo", "Go", "To"]),
    };
}
