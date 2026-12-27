using Xunit;

namespace Klyroo.Form.Tests;

// The hooks and the save step of a submission are the code of the app: they run on the context of the caller (the renderer of a Blazor circuit, the UI thread of
// MAUI), where they may render, navigate or touch views, even after an earlier hook awaited something that completed on another thread.
public sealed class SubmitContextTests
{
    // A context that runs its work on the thread pool and marks it, as the dispatcher of a Blazor circuit does.
    private sealed class UiContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => ThreadPool.QueueUserWorkItem(_ =>
        {
            var previous = Current;
            SetSynchronizationContext(this);
            try
            {
                d(state);
            }
            finally
            {
                SetSynchronizationContext(previous);
            }
        });

        public override SynchronizationContext CreateCopy() => this;

        public Task<T> Run<T>(Func<Task<T>> action)
        {
            var done = new TaskCompletionSource<Task<T>>(TaskCreationOptions.RunContinuationsAsynchronously);
            Post(_ => done.SetResult(action()), null);
            return done.Task.Unwrap();
        }
    }

    // Completes on a thread-pool thread, with no context: what an I/O call does.
    private static async Task OffContext()
    {
        await Task.Delay(5).ConfigureAwait(false);
        await Task.Yield();
    }

    [Fact]
    public async Task The_hooks_and_the_save_step_run_on_the_context_of_the_caller()
    {
        var ui = new UiContext();
        var seen = new List<(string Step, bool OnUi)>();
        var schema = FormSchema.For<Signup>(s =>
        {
            s.Field(m => m.Name);
            s.OnBeforeSubmit(async (_, _) =>
            {
                seen.Add(("before", SynchronizationContext.Current == ui));
                await OffContext();
                return true;
            });
            s.OnSubmit(async (_, _) =>
            {
                seen.Add(("submit", SynchronizationContext.Current == ui));
                await OffContext();
            });
        });
        var controller = new FormController<Signup>(schema, new Signup { Name = "Ada" });

        var saved = await ui.Run(() => controller.SubmitAsync(async (_, _) =>
        {
            seen.Add(("save", SynchronizationContext.Current == ui));
            await OffContext();
            return true;
        }));

        Assert.True(saved);
        Assert.Equal([("before", true), ("submit", true), ("save", true)], seen);
    }
}
