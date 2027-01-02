using System.Globalization;

namespace Klyroo.Form;

public static partial class FormMessageLocales
{
    // Draft translation, marked for review by a native speaker before a stable release.
    /// <summary>简体中文 (zh-Hans). Needs review.</summary>
    public static FormMessages ZhCn { get; } = new()
    {
        Required = "此字段为必填项",
        MinValue = n => $"值不能小于 {Digits(n, ".")}",
        MaxValue = n => $"值不能大于 {Digits(n, ".")}",
        MaxLength = n => $"最多 {Number(n, ".")} 个字符",
        DateRangeOrder = "结束日期不能早于开始日期",
        FileTooLarge = (name, size) => $"{name} 超过 {size}",
        FileTypeNotAllowed = (name, accept) => $"{name} 不是允许的类型（{accept}）",
        SingleFileOnly = "只能选择一个文件",
        TooManyFiles = n => $"最多只能选择 {n} 个文件",
        FilesTooLarge = size => $"文件总大小超过 {size}",
        WholeNumber = "请输入整数",
        NumberOutOfRange = (min, max) => $"请输入介于 {Digits(min, ".")} 和 {Digits(max, ".")} 之间的数字",
        InvalidIdentifier = "请输入有效的标识符",
        InvalidValue = "请输入有效的值",
        MinLength = n => $"至少 {n} 个字符",
        MinItems = n => $"至少需要 {n} 项",
        MaxItems = n => $"最多 {n} 项",
        GreaterThan = n => $"值必须大于 {Digits(n, ".")}",
        LessThan = n => $"值必须小于 {Digits(n, ".")}",
        InvalidFormat = "格式不正确",
        InvalidEmail = "请输入有效的电子邮件地址",
        InvalidPhone = "请输入有效的电话号码",
        InvalidUrl = "请输入完整的网址，例如 https://example.com",
        InvalidCreditCard = "请输入有效的卡号",
        MustMatch = name => $"必须与“{name}”一致",
        FileSize = bytes => FormFileValue.FormatSize(bytes, ".", ["B", "KB", "MB", "GB", "TB"]),
    };
}
