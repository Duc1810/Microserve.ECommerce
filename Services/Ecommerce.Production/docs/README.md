# Product service

- [Product search architecture and test results](product-search-architecture-and-test-results.md)
- [Search implementation guide](search-design.md)
- [Catalog data model](product-catalog-plan.md)

## Verify search locally

From the repository root, download the verified ONNX model assets before starting the Product API or running the embedding reference tests.

```powershell
./Services/Ecommerce.Production/scripts/download-model.ps1
dotnet test Services/Ecommerce.Production/Production.Tests/Production.Tests.csproj
```

Apply the catalog migrations to the target database and verify that the search alias contains the expected product IDs and vectors after sync. The report records results from a local 74-product catalog.
