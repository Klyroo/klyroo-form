using System.Globalization;

namespace Klyroo.Form;

public static partial class FormMessageLocales
{
    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>العربية (ar). Needs review.</summary>
    public static FormMessages Ar { get; } = new()
    {
        Required = "هذا الحقل مطلوب",
        MinValue = n => $"يجب أن تكون القيمة {Digits(n, ".")} على الأقل",
        MaxValue = n => $"يجب ألا تتجاوز القيمة {Digits(n, ".")}",
        MaxLength = n => $"الحد الأقصى {Number(n, ".")} من الأحرف",
        DateRangeOrder = "يجب ألا يكون تاريخ الانتهاء قبل تاريخ البدء",
        FileTooLarge = (name, size) => $"{name} أكبر من {size}",
        FileTypeNotAllowed = (name, accept) => $"{name} ليس من الأنواع المقبولة ({accept})",
        SingleFileOnly = "اختر ملفًا واحدًا فقط",
        TooManyFiles = n => $"الحد الأقصى لعدد الملفات: {n}",
        FilesTooLarge = size => $"مجموع حجم الملفات أكبر من {size}",
        WholeNumber = "أدخل عددًا صحيحًا",
        NumberOutOfRange = (min, max) => $"أدخل رقمًا بين {Digits(min, ".")} و{Digits(max, ".")}",
        InvalidIdentifier = "أدخل معرّفًا صالحًا",
        InvalidValue = "أدخل قيمة صالحة",
        MinLength = n => $"الحد الأدنى {n} من الأحرف",
        MinItems = n => $"الحد الأدنى لعدد العناصر: {n}",
        MaxItems = n => $"الحد الأقصى لعدد العناصر: {n}",
        GreaterThan = n => $"يجب أن تكون القيمة أكبر من {Digits(n, ".")}",
        LessThan = n => $"يجب أن تكون القيمة أقل من {Digits(n, ".")}",
        InvalidFormat = "تنسيق هذه القيمة غير صحيح",
        InvalidEmail = "أدخل عنوان بريد إلكتروني صالحًا",
        InvalidPhone = "أدخل رقم هاتف صالحًا",
        InvalidUrl = "أدخل عنوان ويب كاملًا، مثل https://example.com",
        InvalidCreditCard = "أدخل رقم بطاقة صالحًا",
        MustMatch = name => $"يجب أن تتطابق القيمة مع «{name}»",
        FileSize = bytes => FormFileValue.FormatSize(bytes, ".", ["B", "KB", "MB", "GB", "TB"]),
    };
}
