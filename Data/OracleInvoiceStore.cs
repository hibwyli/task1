using Oracle.ManagedDataAccess.Client;

namespace InventoryPortal.Data;

public sealed class OracleInvoiceStore
{
    private readonly string _connectionString;

    public OracleInvoiceStore(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("Oracle")
            ?? "User Id=system;Password=oracle;Data Source=localhost:1521/XEPDB1";
    }

    public void Initialize()
    {
        using var connection = new OracleConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();

        // Create table if not exists (Oracle style)
        command.CommandText = """
DECLARE
    table_count NUMBER;
BEGIN
    SELECT COUNT(*) INTO table_count FROM user_tables WHERE table_name = 'INVOICES';
    IF table_count = 0 THEN
        EXECUTE IMMEDIATE '
            CREATE TABLE Invoices (
                Id NUMBER GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                Vendor VARCHAR2(255) NOT NULL,
                InvoiceNumber VARCHAR2(255) NOT NULL,
                Amount NUMBER(18,2) NOT NULL,
                Status VARCHAR2(50) NOT NULL,
                Notes VARCHAR2(4000) NOT NULL,
                CreatedAt TIMESTAMP DEFAULT SYSTIMESTAMP NOT NULL
            )';
    END IF;
END;
""";
        command.ExecuteNonQuery();

        command.CommandText = "SELECT COUNT(*) FROM Invoices";
        var count = Convert.ToInt64(command.ExecuteScalar());
        if (count == 0)
        {
            command.CommandText = """
INSERT ALL
    INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt)
        VALUES ('Acme Logistics', 'INV-2026-1001', 1280.75, 'Pending', 'Awaiting receiving confirmation.', SYSTIMESTAMP)
    INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt)
        VALUES ('Globex Office', 'INV-2026-1002', 642.20, 'Approved', 'Office supplies for Q3.', SYSTIMESTAMP + INTERVAL '1' MINUTE)
    INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt)
        VALUES ('Contoso Paper', 'INV-2026-1003', 920.00, 'Paid', 'Paid by bank transfer.', SYSTIMESTAMP + INTERVAL '2' MINUTE)
SELECT 1 FROM DUAL
""";
            command.ExecuteNonQuery();
        }

        // Create vulnerable stored procedure
        // Logs the search query via EXECUTE IMMEDIATE, then returns results
        // The EXECUTE IMMEDIATE with concatenation allows PL/SQL injection
        command.CommandText = """
CREATE OR REPLACE PROCEDURE search_invoices_proc(
    p_query IN VARCHAR2,
    p_cursor OUT SYS_REFCURSOR
) AS
BEGIN
    EXECUTE IMMEDIATE 'INSERT INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes) VALUES (''_log'', ''SEARCH'', 0, ''Log'', ''' || p_query || ''')';
    OPEN p_cursor FOR SELECT Id, Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt FROM Invoices WHERE Vendor LIKE '%' || p_query || '%' AND Vendor != '_log' ORDER BY Id DESC;
END;
""";
        command.ExecuteNonQuery();
    }

    public async Task<IReadOnlyList<InvoiceRow>> ListInvoices()
    {
        var invoices = new List<InvoiceRow>();

        await using var connection = new OracleConnection(_connectionString);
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
        await using var connection = new OracleConnection(_connectionString);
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

        await using var connection = new OracleConnection(_connectionString);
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
        await using var connection = new OracleConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
INSERT INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes, CreatedAt)
VALUES ('{vendor}', '{invoiceNumber}', {amount}, '{status}', '{notes}', SYSTIMESTAMP)
RETURNING Id INTO :newId
""";
        var param = new OracleParameter("newId", OracleDbType.Int32, System.Data.ParameterDirection.Output);
        command.Parameters.Add(param);

        await command.ExecuteNonQueryAsync();
        return Convert.ToInt32(param.Value);
    }

    public async Task<IReadOnlyList<InvoiceRow>> SearchInvoicesProc(string query)
    {
        var invoices = new List<InvoiceRow>();

        await using var connection = new OracleConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandType = System.Data.CommandType.StoredProcedure;
        command.CommandText = "search_invoices_proc";
        command.Parameters.Add(new OracleParameter("p_query", query));
        var curParam = new OracleParameter("p_cursor", OracleDbType.RefCursor, System.Data.ParameterDirection.Output);
        command.Parameters.Add(curParam);

        await command.ExecuteNonQueryAsync();

        var refCursor = (Oracle.ManagedDataAccess.Types.OracleRefCursor)curParam.Value;
        await using var reader = refCursor.GetDataReader();
        while (await reader.ReadAsync())
        {
            invoices.Add(ReadInvoice(reader));
        }

        return invoices;
    }

    private static InvoiceRow ReadInvoice(OracleDataReader reader)
    {
        return new InvoiceRow(
            Convert.ToInt32(reader.GetDecimal(0)),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetDecimal(3),
            reader.GetString(4),
            reader.GetString(5),
            new DateTimeOffset(reader.GetDateTime(6)));
    }
}
