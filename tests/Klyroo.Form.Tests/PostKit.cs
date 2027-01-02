using System.Globalization;
using Xunit;

namespace Klyroo.Form.Tests;

internal static class PostKit
{
    // Nothing waits in a form whose options are all in its schema: the post is bound when the call returns.
    public static void Bind(FormEngine engine, FormPostData data, CultureInfo culture)
    {
        var bound = FormPostBinder.BindAsync(engine, data, culture, CancellationToken.None);
        Assert.Null(bound.Exception);
        Assert.True(bound.IsCompletedSuccessfully);
    }
}
