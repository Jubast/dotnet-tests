# dotnet-tests

A playground for exploring and learning how to use .NET libraries and frameworks. Each area under `src/` is a
small, self-contained project built around writing tests against a real library — the tests themselves are the
notes, doubling as working, runnable documentation of how the library actually behaves (including the
surprising bits, which are called out in comments where they came up).

## Projects

### [src/ODataTests](src/ODataTests)

Exploring the Microsoft OData stack (`Microsoft.OData.Core`, `Microsoft.OData.Edm`, `Microsoft.OData.ModelBuilder`,
`Microsoft.AspNetCore.OData`): building Edm models, parsing OData query options (`$filter`, `$orderby`, `$top`,
`$skip`, `$select`, `$expand`, `$search`), and translating parsed queries into other shapes — rebinding across
an API/EF model boundary, and converting to two different JSON query formats.

`src/ODataTests/Common/` holds the reusable, non-test pieces (`QueryParameters`, the parser, the clause
rebinder, the JSON translators); everything else is `xUnit` tests exercising them.

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download)

## Running tests

```bash
dotnet test src/ODataTests
```
