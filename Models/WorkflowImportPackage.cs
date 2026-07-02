namespace InventoryPortal.Models;

public sealed class WorkflowImportPackage
{
    public string BatchId { get; set; } = "";
    public string SourceSystem { get; set; } = "";
    public List<WorkflowStep> Steps { get; set; } = [];
    public object? Metadata { get; set; }
}
