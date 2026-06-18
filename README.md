# Spare Part Matching API (.NET)

ASP.NET Core Web API port of the Python spare part matching system. It uses exact matching (article + model + description at 100%) and comprehensive technical scoring with a **≥75%** confidence threshold.

## Requirements

- [.NET 9 SDK](https://dotnet.microsoft.com/download)
- `Book1.xlsx` with sheets:
  - **Inventory** — `Itemdesc`, `Itemnum`, `Manufacturer`, `Vendor`, `model_name`, `mfg_name`, `item_nbr`, `item_long_desc`
  - **Vendor_Parts** — `Spare Article`, `Spare Part Name`, `Spare Part Details`
- (Optional, for embeddings) ONNX BGE model files in `models/bge-small-en-v1.5/`

## Quick Start

```bash
cd SparePartMatching.Api
dotnet run
```

Open Swagger UI: `https://localhost:7xxx/swagger`

Place `Book1.xlsx` in the API project directory (or set `Matching:ExcelFilePath` in `appsettings.json`).

## API Endpoints

### Matching (no embeddings required)

| Method | Endpoint | Description |
|--------|----------|-------------|
| `POST` | `/api/matching/single` | Match one spare part |
| `POST` | `/api/matching/batch` | Match multiple spare parts |
| `POST` | `/api/matching/run` | Full run (like Python `__main__`) — saves Excel output |
| `GET` | `/api/matching/settings` | Current thresholds and paths |

### Embeddings (optional — vector search)

| Method | Endpoint | Description |
|--------|----------|-------------|
| `GET` | `/api/embeddings/status` | Check model and index files |
| `POST` | `/api/embeddings/build` | Build inventory + model name indexes |
| `POST` | `/api/embeddings/search/inventory` | Semantic search inventory |
| `POST` | `/api/embeddings/search/model` | Semantic search model names |

## Example Requests

**Match a single spare part:**

```json
POST /api/matching/single
{
  "spareArticle": "ABC-12345",
  "sparePartName": "Ball Bearing",
  "sparePartDetails": "25mm dia deep groove"
}
```

**Run full matching (equivalent to Python script):**

```json
POST /api/matching/run
{
  "saveResultsToExcel": true
}
```

Outputs:
- `spare_matches_exact_comprehensive.xlsx`
- `matches_only.xlsx`
- `no_matches.xlsx`

## Matching Logic

1. **EXACT** — article number + name + description all score ≥100% → `MATCH`
2. **COMPREHENSIVE** — tokens, RapidFuzz (FuzzySharp), dimensions, specs, codes → `MATCH` if ≥75%
3. Otherwise → `NO_MATCH`

## Embedding Model Setup (Optional)

Matching works without embeddings. To enable vector index build/search:

1. Export or download `BAAI/bge-small-en-v1.5` as ONNX
2. Place files in `SparePartMatching.Api/models/bge-small-en-v1.5/`:
   - `model.onnx`
   - `vocab.json`
   - `merges.txt`

Example using Python (one-time):

```bash
pip install optimum onnxruntime huggingface_hub
optimum-cli export onnx --model BAAI/bge-small-en-v1.5 models/bge-small-en-v1.5
huggingface-cli download BAAI/bge-small-en-v1.5 vocab.json merges.txt --local-dir models/bge-small-en-v1.5
```

Copy the ONNX model and tokenizer files into the API `models/bge-small-en-v1.5` folder.

## Python → .NET Mapping

| Python | .NET |
|--------|------|
| `faiss` IndexFlatIP | `VectorIndex` (in-memory cosine/IP search) |
| `fastembed` | `EmbeddingService` (ONNX Runtime) |
| `rapidfuzz` | `FuzzySharp` |
| `pandas` + Excel | `ClosedXML` |
| `pickle` persistence | JSON + binary vector files |

## Configuration

Edit `appsettings.json` → `Matching` section:

```json
{
  "Matching": {
    "ExcelFilePath": "Book1.xlsx",
    "HighConfidenceThreshold": 75,
    "ExactNameMatchThreshold": 100,
    "IndexFolder": "embeddings_new"
  }
}
```
