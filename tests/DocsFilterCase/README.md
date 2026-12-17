# Check one EF Core 10 query

Open **Install → Training studio → NUTS role assessment → Guided practice** in LocalGPT. Choose **Check EF Core in memory**. Both the app and the automated check use the [same typed EF Core exercise](../../src/LocalGPT/Services/Benchmarking/EfCoreFilterExercise.cs). It works with the bundled SQLite provider and uses no installed models or external tools.

For development verification, run `dotnet run --project tests/DocsFilterCase` with the .NET 10 SDK from the repository root. This is the independent check at the end of the [LocalGPT walkthrough](https://localgptbymichi0403.legendarymichi.eu/features#learn-dotnet). It uses SQLite in memory and needs no model or LocalGPT profile.

The [EF Core section of Microsoft’s overview](https://github.com/dotnet/docs/blob/main/docs/core/whats-new/dotnet-10/overview.md#ef-core) describes named query filters. The example uses two tenants, each with a visible and a deleted note. Tenant 1 should see row 1. Calling `IgnoreQueryFilters(["SoftDelete"])` should add row 2 for one query. A fresh query should return just row 1 again. The test fails if either query ever includes row 3 or 4.

The model comparison in the video stopped after two requests. Qwen3 0.6B denied the feature existed, then answered “unsure” with the reviewed excerpt. The assertions check the framework behavior independently. They give no training credit to the model.
