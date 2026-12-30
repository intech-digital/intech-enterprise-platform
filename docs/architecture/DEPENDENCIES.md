# Dependency baseline

Exact pins, generated from manifests/lockfile. NuGet transitive versions: each packages.lock.json.

## Frontend direct

| Package | Version | License |
|---|---|---|
| @axe-core/playwright | 4.14.1 | MPL-2.0 |
| @emotion/react | 11.14.0 | MIT |
| @emotion/styled | 11.14.1 | MIT |
| @mui/material | 7.3.11 | MIT |
| pdfmake | 0.3.16 | MIT (phụ thuộc `sax`: BlueOak-1.0.0) |
| @playwright/test | 1.66.0 | Apache-2.0 |
| @tanstack/react-query | 5.108.7 | MIT |
| @testing-library/jest-dom | 6.9.1 | MIT |
| @testing-library/react | 16.3.3 | MIT |
| @types/node | 24.19.5 | MIT |
| @types/react | 19.3.4 | MIT |
| @types/react-dom | 19.3.0 | MIT |
| @vitejs/plugin-react | 5.2.0 | MIT |
| eslint | 10.17.0 | MIT |
| eslint-plugin-react-hooks | 7.1.1 | MIT |
| jsdom | 27.4.0 | MIT |
| react | 19.3.1 | MIT |
| react-dom | 19.3.1 | MIT |
| react-router-dom | 7.18.7 | MIT |
| typescript | 5.9.3 | Apache-2.0 |
| typescript-eslint | 8.76.0 | MIT |
| vite | 7.3.8 | MIT |
| vitest | 4.1.12 | MIT |

## Backend direct

| Package | Version |
|---|---|
| Lib.Net.Http.WebPush | 3.3.1 |
| BouncyCastle.Cryptography | 2.7.0 |
| Microsoft.AspNetCore.OpenApi | 10.0.16 |
| Microsoft.EntityFrameworkCore | 10.0.16 |
| Microsoft.EntityFrameworkCore.Relational | 10.0.16 |
| Microsoft.EntityFrameworkCore.Design | 10.0.16 |
| Microsoft.Extensions.Hosting | 10.0.16 |
| Microsoft.AspNetCore.Mvc.Testing | 10.0.16 |
| Npgsql.EntityFrameworkCore.PostgreSQL | 10.0.4 |
| StackExchange.Redis | 3.5.0 |
| AWSSDK.S3 | 4.1.100 |
| OpenTelemetry.Extensions.Hosting | 1.22.0 |
| OpenTelemetry.Instrumentation.AspNetCore | 1.21.0 |
| Microsoft.NET.Test.Sdk | 18.13.0 |
| xunit | 2.9.3 |
| xunit.runner.visualstudio | 3.1.5 |
| Testcontainers.PostgreSql | 4.17.0 |
| Testcontainers.Redis | 4.17.0 |

Selection: .NET 10/EF 10 with Npgsql 10; React 19, MUI 7, Vite 7, Vitest 4 and TypeScript 5.9 preserve compatible peer ranges. TypeScript 7 is outside typescript-eslint supported range. ESLint 10 replaces the deprecated 9.x line; jest-dom 6.9.1 avoids the withdrawn breaking 6.10.0 release. Node 24.22.1 satisfies recorded engines. Restore/build/test/audit validate this selected set, not every future patch.

Node transitive license distribution and NuGet package license expressions are recorded in artifacts/license-inventory.json; review uncommon licenses before adding dependencies. MinIO is not installed: attempted versioned official images unavailable; its AGPL licensing and maintenance need review. Production storage provider remains undecided. No project license grant for INTECH code is inferred from dependency licenses.
