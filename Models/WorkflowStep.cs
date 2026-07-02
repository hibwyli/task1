namespace InventoryPortal.Models;

public sealed class WorkflowStep
{
    public string InvoiceNumber { get; set; } = "";
    public string Status { get; set; } = "";
    public string Comment { get; set; } = "";
}
