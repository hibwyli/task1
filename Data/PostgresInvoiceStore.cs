using Npgsql;

namespace InventoryPortal.Data;

public sealed class PostgresInvoiceStore
{
    private readonly string _connectionString;

    public PostgresInvoiceStore(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("PostgreSQL")
            ?? "Host=localhost;Port=5432;Database=invoicehub;Username=postgres;Password=postgres";
    }

    public void Initialize()
    {
        using var connection = new NpgsqlConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
CREATE TABLE IF NOT EXISTS Invoices (
    Id SERIAL PRIMARY KEY,
    Vendor TEXT NOT NULL,
    InvoiceNumber TEXT NOT NULL,
    Amount NUMERIC(18,2) NOT NULL,
    Status TEXT NOT NULL,
    Notes TEXT NOT NULL,
    CreatedAt TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

INSERT INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt)
SELECT 'Acme Logistics', 'INV-2026-1001', 1280.75, 'Pending', 'Awaiting receiving confirmation.', NOW()
WHERE NOT EXISTS (SELECT 1 FROM Invoices);

INSERT INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt)
SELECT 'Globex Office', 'INV-2026-1002', 642.20, 'Approved', 'Office supplies for Q3.', NOW() + INTERVAL '1 minute'
WHERE (SELECT COUNT(*) FROM Invoices) = 1;

INSERT INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt)
SELECT 'Contoso Paper', 'INV-2026-1003', 920.00, 'Paid', 'Paid by bank transfer.', NOW() + INTERVAL '2 minutes'
WHERE (SELECT COUNT(*) FROM Invoices) = 2;
""";
        command.ExecuteNonQuery();
    }

    public async Task<IReadOnlyList<InvoiceRow>> ListInvoices()
    {
        var invoices = new List<InvoiceRow>();

        await using var connection = new NpgsqlConnection(_connectionString);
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
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
SELECT Id, Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt
FROM Invoices
WHERE Id = @id
""";
        command.Parameters.AddWithValue("@id", id);

        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? ReadInvoice(reader) : null;
    }

    public async Task<IReadOnlyList<InvoiceRow>> SearchInvoices(string query)
    {
        var invoices = new List<InvoiceRow>();

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
SELECT Id, Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt
FROM Invoices
WHERE Vendor ILIKE '%{query}%'
ORDER BY Id DESC
""";

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            invoices.Add(ReadInvoice(reader));
        }

        return invoices;
    }

    public async Task<IReadOnlyList<InvoiceRow>> SearchByAmount(string amount)
    {
        var invoices = new List<InvoiceRow>();

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
SELECT Id, Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt
FROM Invoices
WHERE Amount >= {amount}
ORDER BY Amount DESC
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
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
INSERT INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt)
VALUES (@vendor, @invoiceNumber, @amount, @status, @notes, @createdAt)
RETURNING Id;
""";
        command.Parameters.AddWithValue("@vendor", string.IsNullOrWhiteSpace(vendor) ? "Unknown vendor" : vendor);
        command.Parameters.AddWithValue("@invoiceNumber", string.IsNullOrWhiteSpace(invoiceNumber) ? $"INV-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}" : invoiceNumber);
        command.Parameters.AddWithValue("@amount", amount);
        command.Parameters.AddWithValue("@status", string.IsNullOrWhiteSpace(status) ? "Pending" : status);
        command.Parameters.AddWithValue("@notes", notes);
        command.Parameters.AddWithValue("@createdAt", DateTimeOffset.UtcNow);

        var id = (int)(await command.ExecuteScalarAsync() ?? 0);
        return id;
    }

    public async Task<string> UpdateStatus(string invoiceNumber, string status, string comment)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
UPDATE Invoices
SET Status = @status,
    Notes = Notes || ' ' || @comment
WHERE InvoiceNumber = @invoiceNumber;
""";
        command.Parameters.AddWithValue("@status", string.IsNullOrWhiteSpace(status) ? "Pending" : status);
        command.Parameters.AddWithValue("@comment", string.IsNullOrWhiteSpace(comment) ? "" : comment);
        command.Parameters.AddWithValue("@invoiceNumber", invoiceNumber);

        var changed = await command.ExecuteNonQueryAsync();
        return changed == 0
            ? $"Invoice {invoiceNumber} was not found."
            : $"Invoice {invoiceNumber} updated to {status}.";
    }

    private static InvoiceRow ReadInvoice(NpgsqlDataReader reader)
    {
        return new InvoiceRow(
            reader.GetInt32(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetDecimal(3),
            reader.GetString(4),
            reader.GetString(5),
            new DateTimeOffset(reader.GetDateTime(6)));
    }
}