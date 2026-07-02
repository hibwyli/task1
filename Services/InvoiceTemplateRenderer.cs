using RazorLight;

namespace InventoryPortal.Services;

public sealed class InvoiceTemplateRenderer
{
    private readonly RazorLightEngine _engine = new RazorLightEngineBuilder()
        .UseMemoryCachingProvider()
        .Build();

    public Task<string> Render(string template, ReminderTemplateModel model)
    {
        return _engine.CompileRenderStringAsync($"reminder-{Guid.NewGuid():N}", template, model);
    }
}

public sealed record ReminderTemplateModel(
    string Vendor,
    string InvoiceNumber,
    string Amount,
    string Now);
