# InvoiceHub

Local ASP.NET Core accounts-payable demo app with invoice dashboard, SQLite storage, invoice search, reminder template preview, workflow package import, and supplier e-invoice XML import.

Run with Docker:

```bash
docker build -t invoicehub .
docker run --rm -p 8080:8080 invoicehub
```

Open `http://localhost:8080`.

Security PoCs are in `POC.md`. Run them all:

```bash
./pocs/run_all.sh
```

This app intentionally contains SQLi, SSTI, insecure deserialization, and XXE for local training. Keep it on localhost or an isolated lab network.
# task1
# task1
