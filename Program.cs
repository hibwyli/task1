using System.Net;
using System.Text;
using System.Xml;
using InventoryPortal.Data;
using InventoryPortal.Services;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestLineSize = 1_048_576; // 1MB URL limit
});

builder.Services.AddSingleton<InvoiceStore>();
builder.Services.AddSingleton<PostgresInvoiceStore>();
builder.Services.AddSingleton<MySqlInvoiceStore>();
builder.Services.AddSingleton<MsSqlInvoiceStore>();
builder.Services.AddSingleton<OracleInvoiceStore>();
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

    try
    {
        scope.ServiceProvider.GetRequiredService<PostgresInvoiceStore>().Initialize();
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "PostgreSQL initialization skipped — database may not be available.");
    }

    try
    {
        scope.ServiceProvider.GetRequiredService<MySqlInvoiceStore>().Initialize();
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "MySQL initialization skipped — database may not be available.");
    }

    try
    {
        scope.ServiceProvider.GetRequiredService<MsSqlInvoiceStore>().Initialize();
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "MSSQL initialization skipped — database may not be available.");
    }

    try
    {
        scope.ServiceProvider.GetRequiredService<OracleInvoiceStore>().Initialize();
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "Oracle initialization skipped — database may not be available.");
    }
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

// ── PostgreSQL-backed API endpoints ──────────────────────────────────

app.MapGet("/pg/invoices", async (PostgresInvoiceStore store) =>
{
    var invoices = await store.ListInvoices();
    return Results.Ok(invoices);
});

app.MapGet("/pg/invoices/{id:int}", async (int id, PostgresInvoiceStore store) =>
{
    var invoice = await store.GetInvoice(id);
    return invoice is not null ? Results.Ok(invoice) : Results.NotFound();
});

app.MapGet("/pg/invoices/search", async (HttpRequest request, PostgresInvoiceStore store) =>
{
    var query = request.Query["q"].ToString();
    if (string.IsNullOrWhiteSpace(query))
        return Results.Ok(Array.Empty<InvoiceRow>());

    var invoices = await store.SearchInvoices(query);
    return Results.Ok(invoices);
});

app.MapPost("/pg/invoices", async (HttpRequest request, PostgresInvoiceStore store) =>
{
    var form = await request.ReadFormAsync();
    _ = decimal.TryParse(form["amount"].ToString(), out var amount);
    var id = await store.AddInvoice(
        form["vendor"].ToString(),
        form["invoiceNumber"].ToString(),
        amount,
        "Pending",
        form["notes"].ToString());

    return Results.Created($"/pg/invoices/{id}", new { id });
});

// ── MySQL-backed API endpoints ──────────────────────────────────────

app.MapGet("/mysql/invoices", async (MySqlInvoiceStore store) =>
{
    var invoices = await store.ListInvoices();
    return Results.Ok(invoices);
});

app.MapGet("/mysql/invoices/{id:int}", async (int id, MySqlInvoiceStore store) =>
{
    var invoice = await store.GetInvoice(id);
    return invoice is not null ? Results.Ok(invoice) : Results.NotFound();
});

app.MapGet("/mysql/invoices/search", async (HttpRequest request, MySqlInvoiceStore store) =>
{
    var query = request.Query["q"].ToString();
    if (string.IsNullOrWhiteSpace(query))
        return Results.Ok(Array.Empty<InvoiceRow>());

    var invoices = await store.SearchInvoices(query);
    return Results.Ok(invoices);
});

app.MapPost("/mysql/invoices", async (HttpRequest request, MySqlInvoiceStore store) =>
{
    var form = await request.ReadFormAsync();
    _ = decimal.TryParse(form["amount"].ToString(), out var amount);
    var id = await store.AddInvoice(
        form["vendor"].ToString(),
        form["invoiceNumber"].ToString(),
        amount,
        "Pending",
        form["notes"].ToString());

    return Results.Created($"/mysql/invoices/{id}", new { id });
});

// ── MSSQL-backed API endpoints ──────────────────────────────────────

app.MapGet("/mssql/invoices", async (MsSqlInvoiceStore store) =>
{
    var invoices = await store.ListInvoices();
    return Results.Ok(invoices);
});

app.MapGet("/mssql/invoices/{id:int}", async (int id, MsSqlInvoiceStore store) =>
{
    var invoice = await store.GetInvoice(id);
    return invoice is not null ? Results.Ok(invoice) : Results.NotFound();
});

app.MapGet("/mssql/invoices/search", async (HttpRequest request, MsSqlInvoiceStore store) =>
{
    var query = request.Query["q"].ToString();
    if (string.IsNullOrWhiteSpace(query))
        return Results.Ok(Array.Empty<InvoiceRow>());

    var invoices = await store.SearchInvoices(query);
    return Results.Ok(invoices);
});

app.MapPost("/mssql/invoices", async (HttpRequest request, MsSqlInvoiceStore store) =>
{
    var form = await request.ReadFormAsync();
    _ = decimal.TryParse(form["amount"].ToString(), out var amount);
    var id = await store.AddInvoice(
        form["vendor"].ToString(),
        form["invoiceNumber"].ToString(),
        amount,
        "Pending",
        form["notes"].ToString());

    return Results.Created($"/mssql/invoices/{id}", new { id });
});

// ── Oracle-backed API endpoints ─────────────────────────────────────

app.MapGet("/oracle/invoices", async (OracleInvoiceStore store) =>
{
    var invoices = await store.ListInvoices();
    return Results.Ok(invoices);
});

app.MapGet("/oracle/invoices/{id:int}", async (int id, OracleInvoiceStore store) =>
{
    var invoice = await store.GetInvoice(id);
    return invoice is not null ? Results.Ok(invoice) : Results.NotFound();
});

app.MapGet("/oracle/invoices/search", async (HttpRequest request, OracleInvoiceStore store) =>
{
    var query = request.Query["q"].ToString();
    if (string.IsNullOrWhiteSpace(query))
        return Results.Ok(Array.Empty<InvoiceRow>());

    var invoices = await store.SearchInvoices(query);
    return Results.Ok(invoices);
});

app.MapPost("/oracle/invoices", async (HttpRequest request, OracleInvoiceStore store) =>
{
    var form = await request.ReadFormAsync();
    _ = decimal.TryParse(form["amount"].ToString(), out var amount);
    var id = await store.AddInvoice(
        form["vendor"].ToString(),
        form["invoiceNumber"].ToString(),
        amount,
        "Pending",
        form["notes"].ToString());

    return Results.Created($"/oracle/invoices/{id}", new { id });
});

// Vulnerable: calls stored procedure with EXECUTE IMMEDIATE (enables stacked queries via PL/SQL)
app.MapGet("/oracle/invoices/search-proc", async (HttpRequest request, OracleInvoiceStore store) =>
{
    var query = request.Query["q"].ToString();
    if (string.IsNullOrWhiteSpace(query))
        return Results.Ok(Array.Empty<InvoiceRow>());

    var invoices = await store.SearchInvoicesProc(query);
    return Results.Ok(invoices);
});

// ── WAF-protected MySQL endpoints (regex-based keyword filter) ──────
// The WAF blocks common SQLi keywords but can be bypassed with MySQL
// inline comments /*!50000UNION*/, case tricks, whitespace injection, etc.

app.MapGet("/waf/mysql/invoices/search", async (HttpRequest request, MySqlInvoiceStore store) =>
{
    var query = request.Query["q"].ToString();
    if (string.IsNullOrWhiteSpace(query))
        return Results.Ok(Array.Empty<InvoiceRow>());

    var wafResult = SimpleWaf.Check(query);
    if (wafResult is not null)
        return Results.Json(new { error = "Forbidden", reason = wafResult }, statusCode: 403);

    var invoices = await store.SearchInvoices(query);
    return Results.Ok(invoices);
});

app.MapPost("/waf/mysql/invoices", async (HttpRequest request, MySqlInvoiceStore store) =>
{
    var form = await request.ReadFormAsync();
    var vendor = form["vendor"].ToString();
    var notes = form["notes"].ToString();

    var wafVendor = SimpleWaf.Check(vendor);
    if (wafVendor is not null)
        return Results.Json(new { error = "Forbidden", reason = wafVendor }, statusCode: 403);
    var wafNotes = SimpleWaf.Check(notes);
    if (wafNotes is not null)
        return Results.Json(new { error = "Forbidden", reason = wafNotes }, statusCode: 403);

    _ = decimal.TryParse(form["amount"].ToString(), out var amount);
    var id = await store.AddInvoice(vendor, form["invoiceNumber"].ToString(), amount, "Pending", notes);
    return Results.Created($"/waf/mysql/invoices/{id}", new { id });
});

// ── WAF-protected PostgreSQL endpoint (quote filter) ────────────────
// Numeric injection: WHERE Amount >= {input}  (no quote breakout needed)
// WAF blocks quotes, backslashes, hex literals.
// Bypass: $$dollar$$ quoting and CHR()||CHR() to build string literals.

app.MapGet("/waf/pg/invoices/search", async (HttpRequest request, PostgresInvoiceStore store) =>
{
    var amount = request.Query["amount"].ToString();
    if (string.IsNullOrWhiteSpace(amount))
        return Results.Ok(Array.Empty<InvoiceRow>());

    var wafResult = QuoteWaf.Check(amount);
    if (wafResult is not null)
        return Results.Json(new { error = "Forbidden", reason = wafResult }, statusCode: 403);

    var invoices = await store.SearchByAmount(amount);
    return Results.Ok(invoices);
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

// ── Quote WAF: blocks quotes and escape chars (PostgreSQL) ──────────
static class QuoteWaf
{
    public static string? Check(string input)
    {
        if (input.Contains('\''))
            return "Blocked by WAF: single quote detected";
        if (input.Contains('"'))
            return "Blocked by WAF: double quote detected";
        if (input.Contains('\\'))
            return "Blocked by WAF: backslash detected";
        if (System.Text.RegularExpressions.Regex.IsMatch(input, @"0x[0-9a-fA-F]+"))
            return "Blocked by WAF: hex literal detected";
        if (System.Text.RegularExpressions.Regex.IsMatch(input, @"\\x[0-9a-fA-F]"))
            return "Blocked by WAF: hex escape detected";
        return null;
    }
}

// ── Simple WAF: regex keyword filter ────────────────────────────────
static class SimpleWaf
{
    private static readonly string[] _blocked = [
        @"\bunion\b", @"\bselect\b", @"\binsert\b", @"\bupdate\b", @"\bdelete\b",
        @"\bdrop\b", @"\bor\b", @"\band\b", @"\border\s+by\b", @"\bgroup\s+by\b",
        @"\binformation_schema\b", @"\bconcat\b", @"\bgroup_concat\b",
        @"\bload_file\b", @"\binto\s+outfile\b", @"\binto\s+dumpfile\b",
        @"\bbenchmark\b", @"\bsleep\b", @"\bversion\b",
    ];

    public static string? Check(string input)
    {
        // strip C-style comments before checking (/* ... */)
        var stripped = System.Text.RegularExpressions.Regex.Replace(input, @"/\*.*?\*/", " ");
        foreach (var pattern in _blocked)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(
                    stripped, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                return $"Blocked by WAF: matched '{pattern}'";
        }
        return null;
    }
}
