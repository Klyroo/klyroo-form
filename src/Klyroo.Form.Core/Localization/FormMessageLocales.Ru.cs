using System.Globalization;

namespace Klyroo.Form;

public static partial class FormMessageLocales
{
    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>Русский (ru). Needs review.</summary>
    public static FormMessages Ru { get; } = new()
    {
        Required = "Это поле обязательно",
        MinValue = n => $"Значение должно быть не меньше {Digits(n, ",")}",
        MaxValue = n => $"Значение должно быть не больше {Digits(n, ",")}",
        MaxLength = n => $"Не более {n} " + RussianPlural(n, "символа", "символов", "символов"),
        DateRangeOrder = "Дата окончания не может быть раньше даты начала",
        FileTooLarge = (name, size) => $"{name} больше {size}",
        FileTypeNotAllowed = (name, accept) => $"{name}: недопустимый тип ({accept})",
        SingleFileOnly = "Выберите только один файл",
        TooManyFiles = n => $"Выберите не более {n} " + RussianPlural(n, "файла", "файлов", "файлов"),
        FilesTooLarge = size => $"Общий размер файлов больше {size}",
        WholeNumber = "Введите целое число",
        NumberOutOfRange = (min, max) => $"Введите число от {Digits(min, ",")} до {Digits(max, ",")}",
        InvalidIdentifier = "Введите корректный идентификатор",
        InvalidValue = "Введите допустимое значение",
        MinLength = n => $"Не менее {n} " + RussianPlural(n, "символа", "символов", "символов"),
        MinItems = n => $"Нужно не менее {n} " + RussianPlural(n, "элемента", "элементов", "элементов"),
        MaxItems = n => $"Не более {n} " + RussianPlural(n, "элемента", "элементов", "элементов"),
        GreaterThan = n => $"Значение должно быть больше {Digits(n, ",")}",
        LessThan = n => $"Значение должно быть меньше {Digits(n, ",")}",
        InvalidFormat = "Значение имеет неверный формат",
        InvalidEmail = "Введите корректный адрес электронной почты",
        InvalidPhone = "Введите корректный номер телефона",
        InvalidUrl = "Введите полный веб-адрес, например https://example.com",
        InvalidCreditCard = "Введите корректный номер карты",
        MustMatch = name => $"Должно совпадать с полем «{name}»",
        FileSize = bytes => FormFileValue.FormatSize(bytes, ",", ["Б", "КБ", "МБ", "ГБ", "ТБ"]),
    };
}
