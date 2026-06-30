# Spare Part Matching System (.NET)

ASP.NET Core Web API port of the Python spare part matching system, structured as a layered .NET solution with Lilly Excel format support (`Korber_Partdata` → `Korber_Results`).

## Solution Structure

```
SparePartMatching.sln
├── SparePartMatching.Api            # REST API (controllers, DI bootstrap)
├── SparePartMatching.Application    # Matching, scoring, text processing
├── SparePartMatching.Core           # Domain models, interfaces, settings
├── SparePartMatching.Infrastructure # Excel, ONNX embeddings, vector search
└── SparePartMatching.Console        # CLI runner for batch matching
```

## Requirements

- [.NET 9 SDK](https://dotnet.microsoft.com/download) (net10.0 when available)
- Lilly Excel workbook with sheets:
  - **Inventory_Data** — `item_nbr`, `item_long_desc`, `mfg_name`, `model_name`, `vendor_name`
  - **Korber_Partdata** — `Spare Article`, `Spare Desc`, `Spare Part Name`, `Spare Part Details`
- (Optional) ONNX BGE model in `models/bge-small-en-v1.5/`

## Quick Start

```bash
cd SparePartMatching.Api
dotnet run
```

Swagger UI: `https://localhost:7xxx/swagger`

Default Excel path is configured in `appsettings.json` to the Lilly sample file.

## API Endpoints

| Method | Endpoint | Description |
|--------|----------|-------------|
| `POST` | `/api/matching/run` | Full matching run + Excel export |
| `POST` | `/api/matching/rebuild-index` | Rebuild embedding vector indexes |
| `GET` | `/api/matching/status` | Job status, model/index readiness |
| `POST` | `/api/matching/single` | Match one spare part |
| `POST` | `/api/matching/batch` | Match multiple spare parts |
| `POST` | `/api/spare-part-matching/exact-match` | Exact matching from JSON inventory + spare data |
| `GET` | `/api/matching/settings` | Current configuration |

### Run full matching (Lilly format)

```json
POST /api/matching/run
{
  "saveResultsToExcel": true,
  "outputFormat": "korber"
}
```

**Outputs:**
- `spare_matches_exact_comprehensive.xlsx` — all results with full scores
- `matches_only.xlsx` — matched rows only
- `no_matches.xlsx` — unmatched rows
- `Korber_Results.xlsx` — Lilly Korber summary format

### Exact matching from JSON only

```json
POST /api/spare-part-matching/exact-match
{
  "inventory": [
    {
      "itemNbr": "INV-1001",
      "itemLongDesc": "PLASTIC INSERT FOR ATN12.7",
      "mfgName": "Lilly",
      "modelName": "1021965 ATN12.7"
    }
  ],
  "spares": [
    {
      "spareArticle": "1021965",
      "spareDesc": "PLASTIC INSERT FOR ATN12.7",
      "sparePartName": "PLASTIC",
      "sparePartDetails": "INSERT FOR ATN12.7"
    }
  ]
}
```

This endpoint does not load or upload Excel files. It only uses the JSON data in the request body and returns `results` plus `summary`.

### CLI batch run

```bash
dotnet run --project SparePartMatching.Console -- "path/to/workbook.xlsx"
```

## Matching Logic

1. **Candidate lookup** — article/model number index over 130K+ inventory rows
2. **EXACT** — article found in model (`EXACT_ARTICLE_FOUND_IN_MODEL`) or number + name + description at 100%
3. **COMPREHENSIVE** — weighted scoring (tokens 20%, details 20%, dimensions 25%, specs 15%, codes 10%, name 10%)
4. **MATCH** if final score ≥ 75%, else **NO_MATCH**

## Performance

Validated against Lilly sample:
- **134,309** inventory rows
- **208** Korber spare parts
- **~4 minutes** end-to-end

## Embedding Setup (Optional)

Matching works without embeddings. For vector index build:

1. Export `BAAI/bge-small-en-v1.5` to ONNX
2. Place in `SparePartMatching.Api/models/bge-small-en-v1.5/`:
   - `model.onnx`, `vocab.json`, `merges.txt`
3. Call `POST /api/matching/rebuild-index`

## Configuration

`appsettings.json` → `Matching`:

```json
{
  "ExcelFilePath": "Exel/Lilly Spare Reconcilation Results_4June.xlsx",
  "InventorySheetName": "Inventory_Data",
  "VendorPartsSheetName": "Korber_Partdata",
  "OutputFormat": "korber",
  "HighConfidenceThreshold": 75
}
```
