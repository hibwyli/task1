using Microsoft.Data.Sqlite;

namespace InventoryPortal.Data;

public sealed class InvoiceStore
{
    private readonly string _connectionString;

    public InvoiceStore(IWebHostEnvironment environment)
    {
        var dataDirectory = Path.Combine(environment.ContentRootPath, "App_Data");
        Directory.CreateDirectory(dataDirectory);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataDirectory, "invoices.db")
        }.ToString();
    }

    public void Initialize()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
CREATE TABLE IF NOT EXISTS Invoices (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Vendor TEXT NOT NULL,
    InvoiceNumber TEXT NOT NULL,
    Amount REAL NOT NULL,
    Status TEXT NOT NULL,
    Notes TEXT NOT NULL,
    CreatedAt TEXT NOT NULL
);

INSERT INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt)
SELECT 'Acme Logistics', 'INV-2026-1001', 1280.75, 'Pending', 'Awaiting receiving confirmation.', datetime('now')
WHERE NOT EXISTS (SELECT 1 FROM Invoices);

INSERT INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt)
SELECT 'Globex Office', 'INV-2026-1002', 642.20, 'Approved', 'Office supplies for Q3.', datetime('now', '+1 minute')
WHERE (SELECT COUNT(*) FROM Invoices) = 1;

INSERT INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt)
SELECT 'Contoso Paper', 'INV-2026-1003', 920.00, 'Paid', 'Paid by bank transfer.', datetime('now', '+2 minutes')
WHERE (SELECT COUNT(*) FROM Invoices) = 2;
""";
        command.ExecuteNonQuery();
    }

    public async Task<IReadOnlyList<InvoiceRow>> ListInvoices()
    {
        var invoices = new List<InvoiceRow>();

        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
SELECT Id, Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt
FROM Invoices
ORDER BY Id DESC
""";

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            invoices.Add(ReadInvoice(reader));
        }

        return invoices;
    }

    public async Task<InvoiceRow?> GetInvoice(int id)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
SELECT Id, Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt
FROM Invoices
WHERE Id = $id
""";
        command.Parameters.AddWithValue("$id", id);

        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? ReadInvoice(reader) : null;
    }

    public async Task<IReadOnlyList<InvoiceRow>> SearchInvoices(string query)
    {
        var invoices = new List<InvoiceRow>();

        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
SELECT Id, Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt
FROM Invoices
WHERE Vendor LIKE '%{query}%'
   OR InvoiceNumber LIKE '%{query}%'
   OR Status LIKE '%{query}%'
   OR Notes LIKE '%{query}%'
ORDER BY Id DESC
""";

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            invoices.Add(ReadInvoice(reader));
        }

        return invoices;
    }

    public async Task<int> AddInvoice(string vendor, string invoiceNumber, decimal amount, string status, string notes)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
INSERT INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt)
VALUES ($vendor, $invoiceNumber, $amount, $status, $notes, $createdAt);
SELECT last_insert_rowid();
""";
        command.Parameters.AddWithValue("$vendor", string.IsNullOrWhiteSpace(vendor) ? "Unknown vendor" : vendor);
        command.Parameters.AddWithValue("$invoiceNumber", string.IsNullOrWhiteSpace(invoiceNumber) ? $"INV-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}" : invoiceNumber);
        command.Parameters.AddWithValue("$amount", amount);
        command.Parameters.AddWithValue("$status", string.IsNullOrWhiteSpace(status) ? "Pending" : status);
        command.Parameters.AddWithValue("$notes", notes);
        command.Parameters.AddWithValue("$createdAt", DateTimeOffset.UtcNow.ToString("O"));

        var id = (long)(await command.ExecuteScalarAsync() ?? 0L);
        return (int)id;
    }

    public async Task<string> UpdateStatus(string invoiceNumber, string status, string comment)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
UPDATE Invoices
SET Status = $status,
    Notes = Notes || ' ' || $comment
WHERE InvoiceNumber = $invoiceNumber;
SELECT changes();
""";
        command.Parameters.AddWithValue("$status", string.IsNullOrWhiteSpace(status) ? "Pending" : status);
        command.Parameters.AddWithValue("$comment", string.IsNullOrWhiteSpace(comment) ? "" : comment);
        command.Parameters.AddWithValue("$invoiceNumber", invoiceNumber);

        var changed = (long)(await command.ExecuteScalarAsync() ?? 0L);
        return changed == 0
            ? $"Invoice {invoiceNumber} was not found."
            : $"Invoice {invoiceNumber} updated to {status}.";
    }

    private static InvoiceRow ReadInvoice(SqliteDataReader reader)
    {
        return new InvoiceRow(
            reader.GetInt32(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetDecimal(3),
            reader.GetString(4),
            reader.GetString(5),
            DateTimeOffset.Parse(reader.GetString(6)));
    }
}

public sealed record InvoiceRow(
    int Id,
    string Vendor,
    string InvoiceNumber,
    decimal Amount,
    string Status,
    string Notes,
    DateTimeOffset CreatedAt);
