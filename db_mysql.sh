#!/bin/bash

# Start MySQL Docker container and seed data
CONTAINER_NAME="mysql"
PORT=3307
PASSWORD="root"
DATABASE="invoicehub"

# Stop and remove existing container
docker stop $CONTAINER_NAME 2>/dev/null
docker rm $CONTAINER_NAME 2>/dev/null

# Start fresh container
docker run -d --name $CONTAINER_NAME -p $PORT:3306 \
  -e MYSQL_ROOT_PASSWORD=$PASSWORD \
  -e MYSQL_DATABASE=$DATABASE \
  mysql:8.0 --secure-file-priv=""

echo "Waiting for MySQL to start..."
sleep 20

# Make plugin dir writable for UDF exploitation
docker exec $CONTAINER_NAME chmod 777 /usr/lib64/mysql/plugin/

# Create table and seed data
docker exec -i $CONTAINER_NAME mysql -u root -p$PASSWORD $DATABASE <<'SQL'
CREATE TABLE IF NOT EXISTS Invoices (
    Id INT AUTO_INCREMENT PRIMARY KEY,
    Vendor VARCHAR(255) NOT NULL,
    InvoiceNumber VARCHAR(255) NOT NULL,
    Amount DECIMAL(18,2) NOT NULL,
    Status VARCHAR(50) NOT NULL,
    Notes TEXT NOT NULL,
    CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
);
INSERT INTO Invoices (Vendor, InvoiceNumber, Amount, Status, Notes) VALUES
('Acme Logistics', 'INV-2026-1001', 1280.75, 'Pending', 'Awaiting receiving confirmation.'),
('Globex Office', 'INV-2026-1002', 642.20, 'Approved', 'Office supplies for Q3.'),
('Contoso Paper', 'INV-2026-1003', 920.00, 'Paid', 'Paid by bank transfer.'),
('Initech Solutions', 'INV-2026-1004', 3450.00, 'Pending', 'IT infrastructure upgrade.'),
('Umbrella Corp', 'INV-2026-1005', 1875.50, 'Approved', 'Lab equipment maintenance.');
SQL

echo "MySQL ready on port $PORT"
echo "Connect: docker exec -it $CONTAINER_NAME mysql -u root -p$PASSWORD $DATABASE"
