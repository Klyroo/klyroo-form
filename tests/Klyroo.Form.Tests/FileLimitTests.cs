using Bunit;
using Klyroo.Form.Dynamic;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Form.Tests;

public sealed class Attachments
{
    public List<FormFileValue> Files { get; set; } = [];
}

// MaxFiles and MaxTotalBytes bound what a field with several files takes, and what the components read into memory for it.
public sealed class FileLimitTests : BunitContext
{
    public FileLimitTests()
    {
        Services.AddKlyrooForm();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static DynamicFormController Form(int? maxFiles = null, long? maxTotalBytes = null) => new(new DynamicFormSchema
    {
        FormKey = "files",
        Fields =
        [
            new DynamicFieldSchema { Key = "docs", Kind = FormFieldKind.File, Label = "Docs", Multiple = true, MaxFiles = maxFiles, MaxTotalBytes = maxTotalBytes },
        ],
    });

    private static List<FormFileValue> Files(params int[] sizes) =>
        [.. sizes.Select((size, i) => FormFileValue.FromBytes($"f{i}.txt", new byte[size], "text/plain"))];

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Condition not met.");
            await Task.Delay(5, Xunit.TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public void More_files_than_MaxFiles_fail_validation()
    {
        var form = Form(maxFiles: 2);
        form.SetValue("docs", Files(1, 1, 1));

        Assert.False(form.Validate());
        Assert.Equal(FormMessages.Default.TooManyFiles(2), form.GetError("docs"));

        form.SetValue("docs", Files(1, 1));
        Assert.True(form.Validate());
    }

    [Fact]
    public void Files_whose_sizes_add_up_above_MaxTotalBytes_fail_validation()
    {
        var form = Form(maxTotalBytes: 10);
        form.SetValue("docs", Files(6, 6));

        Assert.False(form.Validate());
        Assert.Equal(FormMessages.Default.FilesTooLarge("10 B"), form.GetError("docs"));

        form.SetValue("docs", Files(5, 5));
        Assert.True(form.Validate());
    }

    [Fact]
    public void Without_the_limits_any_number_of_files_is_accepted_as_before()
    {
        var form = Form();
        form.SetValue("docs", Files([.. Enumerable.Repeat(1, 50)]));

        Assert.True(form.Validate());
    }

    [Fact]
    public void The_typed_builder_sets_both_limits()
    {
        FormField<Attachments, List<FormFileValue>> files = null!;
        var schema = FormSchema.For<Attachments>(s => files = s.Field(m => m.Files, f => f.MaxFiles(1).MaxTotalBytes(4)));
        var form = new FormController<Attachments>(schema);

        form.Set(files, Files(1, 1));
        Assert.False(form.Validate());
        form.Set(files, Files(5));
        Assert.False(form.Validate());
        form.Set(files, Files(4));
        Assert.True(form.Validate());
    }

    [Fact]
    public async Task Files_beyond_MaxFiles_are_not_read()
    {
        var form = Form(maxFiles: 1);
        var cut = Render<KlyDynamicFormEngine>(p => p.Add(c => c.Form, form));

        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("one", "a.txt"), InputFileContent.CreateFromText("two", "b.txt"));
        await Until(() => form.GetValue("docs") is not null);

        var files = Assert.IsType<List<FormFileValue>>(form.GetValue("docs"));
        Assert.Equal(2, files.Count);
        foreach (var file in files)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await file.OpenReadAsync(Xunit.TestContext.Current.CancellationToken));
        }
        Assert.Contains(FormMessages.Default.TooManyFiles(1), cut.Find("[data-slot=form-field-error]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Files_past_MaxTotalBytes_are_not_read()
    {
        var form = Form(maxTotalBytes: 5);
        var cut = Render<KlyDynamicFormEngine>(p => p.Add(c => c.Form, form));

        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("abc", "a.txt"), InputFileContent.CreateFromText("defg", "b.txt"));
        await Until(() => form.GetValue("docs") is not null);

        var files = Assert.IsType<List<FormFileValue>>(form.GetValue("docs"));
        await using (var first = await files[0].OpenReadAsync(Xunit.TestContext.Current.CancellationToken))
        {
            Assert.Equal(3, first.Length);
        }
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await files[1].OpenReadAsync(Xunit.TestContext.Current.CancellationToken));
        Assert.Contains(FormMessages.Default.FilesTooLarge("5 B"), cut.Find("[data-slot=form-field-error]").TextContent, StringComparison.Ordinal);
    }
}
