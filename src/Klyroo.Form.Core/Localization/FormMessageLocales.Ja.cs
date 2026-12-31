using System.Globalization;

namespace Klyroo.Form;

public static partial class FormMessageLocales
{
    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>日本語 (ja). Needs review.</summary>
    public static FormMessages Ja { get; } = new()
    {
        Required = "この項目は必須です",
        MinValue = n => $"{Number(n, ".")} 以上の値を入力してください",
        MaxValue = n => $"{Number(n, ".")} 以下の値を入力してください",
        MaxLength = n => $"{Number(n, ".")} 文字以内で入力してください",
        DateRangeOrder = "終了日は開始日より前にできません",
        FileTooLarge = (name, size) => $"{name} は {size} を超えています",
        FileTypeNotAllowed = (name, accept) => $"{name} は許可されていない形式です（{accept}）",
        SingleFileOnly = "ファイルは1つだけ選択してください",
        TooManyFiles = n => $"ファイルは{n}個まで選択してください",
        FilesTooLarge = size => $"ファイルの合計が {size} を超えています",
        WholeNumber = "整数を入力してください",
        NumberOutOfRange = (min, max) => $"{Digits(min, ".")} から {Digits(max, ".")} までの数値を入力してください",
        InvalidIdentifier = "有効な識別子を入力してください",
        InvalidValue = "有効な値を入力してください",
        MinLength = n => $"{n} 文字以上で入力してください",
        MinItems = n => $"{n} 件以上必要です",
        MaxItems = n => $"{n} 件以内にしてください",
        GreaterThan = n => $"{Digits(n, ".")} より大きい値を入力してください",
        LessThan = n => $"{Digits(n, ".")} より小さい値を入力してください",
        InvalidFormat = "形式が正しくありません",
        InvalidEmail = "有効なメールアドレスを入力してください",
        InvalidPhone = "有効な電話番号を入力してください",
        InvalidUrl = "https://example.com のような完全な URL を入力してください",
        InvalidCreditCard = "有効なカード番号を入力してください",
        MustMatch = name => $"「{name}」と同じ値を入力してください",
        FileSize = bytes => FormFileValue.FormatSize(bytes, ".", ["B", "KB", "MB", "GB", "TB"]),
    };
}
