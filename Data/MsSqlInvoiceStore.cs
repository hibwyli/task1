using Microsoft.Data.SqlClient;

namespace InventoryPortal.Data;

public sealed class MsSqlInvoiceStore
{
    private readonly string _connectionString;

    public MsSqlInvoiceStore(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("MSSQL")
            ?? "Server=localhost,1433;Database=invoicehub;User Id=sa;Password=Admin123!;TrustServerCertificate=True";
    }

    public void Initialize()
    {
        using var connection = new SqlConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
IF NOT EXISTS (SELECT * FROM sysobjects WHERE name='Invoices' AND xtype='U')
CREATE TABLE Invoices (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    Vendor NVARCHAR(255) NOT NULL,
    InvoiceNumber NVARCHAR(255) NOT NULL,
    Amount DECIMAL(18,2) NOT NULL,
    Status NVARCHAR(50) NOT NULL,
    Notes NVARCHAR(MAX) NOT NULL,
    CreatedAt DATETIME2 NOT NULL DEFAULT GETDATE()
);
""";
        command.ExecuteNonQuery();

        command.CommandText = "SELECT COUNT(*) FROM Invoices";
        var count = (int)command.ExecuteScalar()!;
        if (count == 0)
        {
            command.CommandText = """
INSERT INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt) VALUES
('Acme Logistics', 'INV-2026-1001', 1280.75, 'Pending', 'Awaiting receiving confirmation.', GETDATE()),
('Globex Office', 'INV-2026-1002', 642.20, 'Approved', 'Office supplies for Q3.', DATEADD(MINUTE, 1, GETDATE())),
('Contoso Paper', 'INV-2026-1003', 920.00, 'Paid', 'Paid by bank transfer.', DATEADD(MINUTE, 2, GETDATE()));
""";
            command.ExecuteNonQuery();
        }
    }

    public async Task<IReadOnlyList<InvoiceRow>> ListInvoices()
    {
        var invoices = new List<InvoiceRow>();

        await using var connection = new SqlConnection(_connectionString);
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
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
SELECT Id, Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt
FROM Invoices
WHERE Id = {id}
""";

        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? ReadInvoice(reader) : null;
    }

    public async Task<IReadOnlyList<InvoiceRow>> SearchInvoices(string query)
    {
        var invoices = new List<InvoiceRow>();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
SELECT Id, Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt
FROM Invoices
WHERE Vendor LIKE '%{query}%'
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
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
INSERT INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt)
VALUES ('{vendor}', '{invoiceNumber}', {amount}, '{status}', '{notes}', GETDATE());
SELECT SCOPE_IDENTITY();
""";

        var id = Convert.ToInt32(await command.ExecuteScalarAsync());
        return id;
    }

    private static InvoiceRow ReadInvoice(SqlDataReader reader)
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
