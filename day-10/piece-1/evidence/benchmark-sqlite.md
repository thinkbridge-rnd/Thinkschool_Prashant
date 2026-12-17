```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10251)
12th Gen Intel Core i5-12500H 2.50GHz, 1 CPU, 16 logical and 12 physical cores
.NET SDK 11.0.100
  [Host]     : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v3
  DefaultJob : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v3


```
| Method                                     | Categories                                     | Mean     | Error    | StdDev    | Median   | Ratio | RatioSD | Gen0      | Gen1      | Gen2     | Allocated | Alloc Ratio |
|------------------------------------------- |----------------------------------------------- |---------:|---------:|----------:|---------:|------:|--------:|----------:|----------:|---------:|----------:|------------:|
| Tracking                                   | 1. Orders (10k rows)                           | 49.75 ms | 1.962 ms |  5.754 ms | 49.63 ms |  1.01 |    0.17 | 1500.0000 | 1000.0000 | 400.0000 |  11.37 MB |        1.00 |
| AsNoTracking                               | 1. Orders (10k rows)                           | 23.81 ms | 0.476 ms |  1.246 ms | 23.85 ms |  0.49 |    0.06 |  593.7500 |  375.0000 | 125.0000 |   4.99 MB |        0.44 |
| Projection_Dto                             | 1. Orders (10k rows)                           | 20.62 ms | 0.529 ms |  1.534 ms | 20.61 ms |  0.42 |    0.06 |  562.5000 |  343.7500 |  93.7500 |   4.54 MB |        0.40 |
|                                            |                                                |          |          |           |          |       |         |           |           |          |           |             |
| Include_Tracking                           | 2. Orders + Customer (10k rows, 100 customers) | 86.77 ms | 5.587 ms | 16.297 ms | 87.67 ms |  1.05 |    0.33 | 1666.6667 | 1000.0000 | 333.3333 |  14.92 MB |        1.00 |
| Include_AsNoTracking                       | 2. Orders + Customer (10k rows, 100 customers) | 56.28 ms | 2.692 ms |  7.853 ms | 58.31 ms |  0.68 |    0.20 | 1500.0000 | 1000.0000 | 250.0000 |  11.86 MB |        0.79 |
| Include_AsNoTrackingWithIdentityResolution | 2. Orders + Customer (10k rows, 100 customers) | 89.66 ms | 6.578 ms | 18.007 ms | 96.72 ms |  1.08 |    0.35 | 1000.0000 |         - |        - |  18.43 MB |        1.24 |
