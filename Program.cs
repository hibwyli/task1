using System.Net;
using System.Text;
using System.Xml;
using InventoryPortal.Data;
using InventoryPortal.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<InvoiceStore>();
builder.Services.AddSingleton<WorkflowPackageReader>();
builder.Services.AddSingleton<InvoiceTemplateRenderer>();

var app = builder.Build();

Directory.CreateDirectory(Path.Combine(app.Environment.ContentRootPath, "App_Data"));
File.WriteAllText(
    Path.Combine(app.Environment.ContentRootPath, "App_Data", "company-secret.txt"),
    "InvoiceHub internal signing key: INV-2026-DEMO");

using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<InvoiceStore>().Initialize();
}

app.UseStaticFiles();

app.MapGet("/", async (InvoiceStore store) =>
{
    var invoices = await store.ListInvoices();
    return Results.Content(Page("Dashboard", $"""
<section class="dashboard">
  <header class="dashboard-header">
    <div>
      <p class="eyebrow">Accounts payable</p>
      <h1>InvoiceHub</h1>
      <p class="lead">Track supplier invoices, send payment reminders, import e-invoices, and run invoice workflow packages.</p>
    </div>
    <a class="button-link" href="/invoices/xml">Import e-invoice</a>
  </header>

  <section class="metric-grid">
    <article class="metric">
      <span>Total invoices</span>
      <strong>{invoices.Count}</strong>
    </article>
    <article class="metric">
      <span>Pending review</span>
      <strong>{invoices.Count(i => i.Status.Equals("Pending", StringComparison.OrdinalIgnoreCase))}</strong>
    </article>
    <article class="metric">
      <span>Open balance</span>
      <strong>${invoices.Where(i => !i.Status.Equals("Paid", StringComparison.OrdinalIgnoreCase)).Sum(i => i.Amount):0.00}</strong>
    </article>
  </section>

  <section class="dashboard-grid">
    <section class="panel">
      <h2>New invoice</h2>
      <form method="post" action="/invoices" class="stack">
        <label for="vendor">Vendor</label>
        <input id="vendor" name="vendor" value="Northwind Supplies">
        <label for="invoiceNumber">Invoice number</label>
        <input id="invoiceNumber" name="invoiceNumber" value="INV-2026-1042">
        <label for="amount">Amount</label>
        <input id="amount" name="amount" value="1840.50">
        <label for="notes">Notes</label>
        <textarea id="notes" name="notes" rows="4">Net 30, needs manager approval.</textarea>
        <button type="submit">Create invoice</button>
      </form>
    </section>

    <section class="panel">
      <h2>Operations</h2>
      <div class="tool-links">
        <a href="/search">Search invoices</a>
        <a href="/templates/reminder">Payment reminder template</a>
        <a href="/workflows/import">Import workflow package</a>
        <a href="/invoices/xml">Import supplier e-invoice XML</a>
      </div>
    </section>
  </section>

  <section class="panel">
    <div class="section-heading">
      <h2>Recent invoices</h2>
      <a href="/search">Search</a>
    </div>
    {InvoiceTable(invoices)}
  </section>
</section>
"""), "text/html");
});

app.MapPost("/invoices", async (HttpRequest request, InvoiceStore store) =>
{
    var form = await request.ReadFormAsync();
    _ = decimal.TryParse(form["amount"].ToString(), out var amount);
    await store.AddInvoice(
        form["vendor"].ToString(),
        form["invoiceNumber"].ToString(),
        amount,
        "Pending",
        form["notes"].ToString());

    return Results.Redirect("/");
});

app.MapGet("/search", async (HttpRequest request, InvoiceStore store) =>
{
    var query = request.Query["q"].ToString();
    var invoices = string.IsNullOrWhiteSpace(query)
        ? Array.Empty<InvoiceRow>()
        : await store.SearchInvoices(query);

    return Results.Content(Page("Invoice Search", $"""
<section class="panel">
  <h1>Invoice search</h1>
  <form method="get" action="/search" class="stack">
    <label for="q">Vendor, invoice number, status, or notes</label>
    <div class="row">
      <input id="q" name="q" value="{H(query)}" placeholder="Acme, INV-2026, pending">
      <button type="submit">Search</button>
    </div>
  </form>
</section>
<section class="panel">
  <h2>Results</h2>
  {InvoiceTable(invoices)}
</section>
"""), "text/html");
});

app.MapGet("/invoices/{id:int}/workflow", async (int id, InvoiceStore store) =>
{
    var invoice = await store.GetInvoice(id);
    if (invoice is null)
    {
        return Results.NotFound("Invoice not found.");
    }

    var package = WorkflowPackageReader.CreatePackage(invoice);
    return Results.Content(Page("Workflow Package", $"""
<section class="panel">
  <h1>Workflow package</h1>
  <p class="muted">This package can be copied into workflow import to update invoice status.</p>
  <textarea rows="14" readonly>{H(package)}</textarea>
</section>
"""), "text/html");
});

app.MapGet("/templates/reminder", () =>
{
    const string template = "Hello @Model.Vendor, invoice @Model.InvoiceNumber for $@Model.Amount is due. Generated at @Model.Now.";
    return Results.Content(Page("Reminder Template", ReminderTemplateForm(template, "Northwind Supplies", "INV-2026-1042", "1840.50", "")), "text/html");
});

app.MapPost("/templates/reminder", async (HttpRequest request, InvoiceTemplateRenderer renderer) =>
{
    var form = await request.ReadFormAsync();
    var template = form["template"].ToString();
    var vendor = form["vendor"].ToString();
    var invoiceNumber = form["invoiceNumber"].ToString();
    var amount = form["amount"].ToString();
    var output = await renderer.Render(template, new ReminderTemplateModel(
        string.IsNullOrWhiteSpace(vendor) ? "vendor" : vendor,
        string.IsNullOrWhiteSpace(invoiceNumber) ? "invoice" : invoiceNumber,
        string.IsNullOrWhiteSpace(amount) ? "0.00" : amount,
        DateTimeOffset.UtcNow.ToString("u")));

    return Results.Content(Page("Reminder Template", ReminderTemplateForm(template, vendor, invoiceNumber, amount, output)), "text/html");
});

app.MapGet("/workflows/import", () =>
{
    const string sample = """
{
  "batchId": "batch-ap-2026-07",
  "sourceSystem": "supplier-portal",
  "steps": [
    {
      "invoiceNumber": "INV-2026-1001",
      "status": "Approved",
      "comment": "Approved by AP lead"
    }
  ],
  "metadata": {
    "importedBy": "ap-bot",
    "priority": "normal"
  }
}
""";

    return Results.Content(Page("Workflow Import", WorkflowImportForm(sample, "")), "text/html");
});

app.MapPost("/workflows/import", async (HttpRequest request, WorkflowPackageReader reader, InvoiceStore store) =>
{
    var form = await request.ReadFormAsync();
    var package = form["package"].ToString();
    string output;

    try
    {
        output = await reader.Process(package, store);
    }
    catch (Exception ex)
    {
        output = $"{ex.GetType().Name}: {ex.Message}";
    }

    return Results.Content(Page("Workflow Import", WorkflowImportForm(package, output)), "text/html");
});

app.MapGet("/invoices/xml", () =>
{
    const string sample = """
<?xml version="1.0"?>
<invoice>
  <vendor>Contoso Paper</vendor>
  <number>INV-XML-7781</number>
  <amount>920.00</amount>
  <notes>Imported from supplier portal</notes>
</invoice>
""";

    return Results.Content(Page("E-Invoice Import", InvoiceXmlForm(sample, "")), "text/html");
});

app.MapPost("/invoices/xml", async (HttpRequest request, InvoiceStore store) =>
{
    var form = await request.ReadFormAsync();
    var xml = form["invoiceXml"].ToString();
    string output;

    try
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Parse,
            XmlResolver = new XmlUrlResolver()
        };

        using var reader = XmlReader.Create(new StringReader(xml), settings);
        var document = new XmlDocument
        {
            XmlResolver = new XmlUrlResolver()
        };
        document.Load(reader);

        var root = document.DocumentElement;
        var vendor = root?.SelectSingleNode("vendor")?.InnerText.Trim() ?? "Unknown XML Vendor";
        var invoiceNumber = root?.SelectSingleNode("number")?.InnerText.Trim() ?? $"XML-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}";
        var amountText = root?.SelectSingleNode("amount")?.InnerText.Trim() ?? "0";
        var notes = root?.SelectSingleNode("notes")?.InnerText.Trim() ?? "Imported from supplier XML.";
        _ = decimal.TryParse(amountText, out var amount);

        var id = await store.AddInvoice(vendor, invoiceNumber, amount, "Imported", notes);
        output = $"Imported invoice #{id}: {invoiceNumber} from {vendor} for ${amount:0.00}. Notes: {notes}";
    }
    catch (Exception ex)
    {
        output = $"{ex.GetType().Name}: {ex.Message}";
    }

    return Results.Content(Page("E-Invoice Import", InvoiceXmlForm(xml, output)), "text/html");
});

app.Run();

static string InvoiceTable(IReadOnlyList<InvoiceRow> invoices)
{
    if (invoices.Count == 0)
    {
        return "<p class=\"muted\">No invoices found.</p>";
    }

    var html = new StringBuilder("<div class=\"table-wrap\"><table><thead><tr><th>Invoice</th><th>Vendor</th><th>Amount</th><th>Status</th><th>Notes</th><th></th></tr></thead><tbody>");
    foreach (var invoice in invoices)
    {
        html.Append($"""
<tr>
  <td>{H(invoice.InvoiceNumber)}</td>
  <td>{H(invoice.Vendor)}</td>
  <td>${invoice.Amount:0.00}</td>
  <td><span class="status">{H(invoice.Status)}</span></td>
  <td>{H(invoice.Notes)}</td>
  <td><a href="/invoices/{invoice.Id}/workflow">Export workflow</a></td>
</tr>
""");
    }

    html.Append("</tbody></table></div>");
    return html.ToString();
}

static string ReminderTemplateForm(string template, string vendor, string invoiceNumber, string amount, string output) => $"""
<section class="panel">
  <h1>Payment reminder template</h1>
  <form method="post" action="/templates/reminder" class="stack">
    <label for="vendor">Vendor</label>
    <input id="vendor" name="vendor" value="{H(vendor)}">
    <label for="invoiceNumber">Invoice number</label>
    <input id="invoiceNumber" name="invoiceNumber" value="{H(invoiceNumber)}">
    <label for="amount">Amount</label>
    <input id="amount" name="amount" value="{H(amount)}">
    <label for="template">Template</label>
    <textarea id="template" name="template" rows="8">{H(template)}</textarea>
    <button type="submit">Preview reminder</button>
  </form>
</section>
{OutputPanel(output)}
""";

static string WorkflowImportForm(string package, string output) => $"""
<section class="panel">
  <h1>Workflow import</h1>
  <form method="post" action="/workflows/import" class="stack">
    <label for="package">Serialized workflow package</label>
    <textarea id="package" name="package" rows="14">{H(package)}</textarea>
    <button type="submit">Run workflow</button>
  </form>
</section>
{OutputPanel(output)}
""";

static string InvoiceXmlForm(string invoiceXml, string output) => $"""
<section class="panel">
  <h1>Supplier e-invoice XML import</h1>
  <form method="post" action="/invoices/xml" class="stack">
    <label for="invoiceXml">Invoice XML</label>
    <textarea id="invoiceXml" name="invoiceXml" rows="12">{H(invoiceXml)}</textarea>
    <button type="submit">Import XML</button>
  </form>
</section>
{OutputPanel(output)}
""";

static string OutputPanel(string output)
{
    if (string.IsNullOrWhiteSpace(output))
    {
        return "";
    }

    return $"<section class=\"panel\"><h2>Result</h2><pre>{H(output)}</pre></section>";
}

static string Page(string title, string body) => $$"""
<!doctype html>
<html lang="en">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <title>{{H(title)}} - InvoiceHub</title>
  <link rel="stylesheet" href="/styles.css">
</head>
<body>
  <header class="topbar">
    <a href="/" class="brand">InvoiceHub</a>
    <nav>
      <a href="/">Dashboard</a>
      <a href="/search">Search</a>
      <a href="/templates/reminder">Templates</a>
      <a href="/workflows/import">Workflows</a>
      <a href="/invoices/xml">XML Import</a>
    </nav>
  </header>
  <main>
    {{body}}
  </main>
</body>
</html>
""";

static string H(string value) => WebUtility.HtmlEncode(value);
