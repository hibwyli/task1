using MySql.Data.MySqlClient;

namespace InventoryPortal.Data;

public sealed class MySqlInvoiceStore
{
    private readonly string _connectionString;

    public MySqlInvoiceStore(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("MySQL")
            ?? "Server=localhost;Port=3307;Database=invoicehub;User=root;Password=root";
    }

    public void Initialize()
    {
        using var connection = new MySqlConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
CREATE TABLE IF NOT EXISTS Invoices (
    Id INT AUTO_INCREMENT PRIMARY KEY,
    Vendor VARCHAR(255) NOT NULL,
    InvoiceNumber VARCHAR(255) NOT NULL,
    Amount DECIMAL(18,2) NOT NULL,
    Status VARCHAR(50) NOT NULL,
    Notes TEXT NOT NULL,
    CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
);
""";
        command.ExecuteNonQuery();

        command.CommandText = "SELECT COUNT(*) FROM Invoices";
        var count = Convert.ToInt64(command.ExecuteScalar());
        if (count == 0)
        {
            command.CommandText = """
INSERT INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt) VALUES
('Acme Logistics', 'INV-2026-1001', 1280.75, 'Pending', 'Awaiting receiving confirmation.', NOW()),
('Globex Office', 'INV-2026-1002', 642.20, 'Approved', 'Office supplies for Q3.', NOW() + INTERVAL 1 MINUTE),
('Contoso Paper', 'INV-2026-1003', 920.00, 'Paid', 'Paid by bank transfer.', NOW() + INTERVAL 2 MINUTE);
""";
            command.ExecuteNonQuery();
        }
    }

    public async Task<IReadOnlyList<InvoiceRow>> ListInvoices()
    {
        var invoices = new List<InvoiceRow>();

        await using var connection = new MySqlConnection(_connectionString);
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
        await using var connection = new MySqlConnection(_connectionString);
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

        await using var connection = new MySqlConnection(_connectionString);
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
        await using var connection = new MySqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
INSERT INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt)
VALUES ('{vendor}', '{invoiceNumber}', {amount}, '{status}', '{notes}', NOW());
SELECT LAST_INSERT_ID();
""";

        var id = Convert.ToInt32(await command.ExecuteScalarAsync());
        return id;
    }

    private static InvoiceRow ReadInvoice(System.Data.Common.DbDataReader reader)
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
