using System.Text;
using InventoryPortal.Data;
using InventoryPortal.Models;
using Newtonsoft.Json;

namespace InventoryPortal.Services;

public sealed class WorkflowPackageReader
{
    private static readonly JsonSerializerSettings SerializerSettings = new()
    {
        TypeNameHandling = TypeNameHandling.All
    };

    public async Task<string> Process(string package, InvoiceStore store)
    {
        var import = JsonConvert.DeserializeObject<WorkflowImportPackage>(package, SerializerSettings)
            ?? throw new InvalidOperationException("Workflow package could not be deserialized.");

        var output = new StringBuilder();
        output.AppendLine($"Batch {import.BatchId} from {import.SourceSystem}");

        foreach (var step in import.Steps)
        {
            var result = await store.UpdateStatus(step.InvoiceNumber, step.Status, step.Comment);
            output.AppendLine(result);
        }

        if (import.Metadata is not null)
        {
            output.AppendLine($"Metadata: {import.Metadata}");
        }

        return output.ToString().Trim();
    }

    public static string CreatePackage(InvoiceRow invoice)
    {
        var package = new WorkflowImportPackage
        {
            BatchId = $"batch-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}",
            SourceSystem = "InvoiceHub",
            Steps =
            [
                new WorkflowStep
                {
                    InvoiceNumber = invoice.InvoiceNumber,
                    Status = "Approved",
                    Comment = "Approved from exported workflow package"
                }
            ],
            Metadata = new
            {
                exportedBy = "invoicehub",
                exportedAt = DateTimeOffset.UtcNow.ToString("u")
            }
        };

        return JsonConvert.SerializeObject(package, Formatting.Indented);
    }
}
