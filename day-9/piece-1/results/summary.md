# Day 9 Piece 1 - measured results

Server: localhost\SQLEXPRESS, database: IsolationDay9 (READ_COMMITTED_SNAPSHOT OFF). Generated 2026-12-16 09:44.

| Anomaly | READ UNCOMMITTED | READ COMMITTED | REPEATABLE READ | SERIALIZABLE | Lowest level that prevents it |
|---|---|---|---|---|---|
| Dirty read | HAPPENED | prevented | prevented | prevented | **READ COMMITTED** |
| Non-repeatable read | HAPPENED | HAPPENED | prevented | prevented | **REPEATABLE READ** |
| Phantom read | HAPPENED | HAPPENED | HAPPENED | prevented | **SERIALIZABLE** |
