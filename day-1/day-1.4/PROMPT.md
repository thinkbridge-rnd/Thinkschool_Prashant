# Prompt: Generate a Deliberately Bad OrderController

Create a deliberately poorly designed ASP.NET Core 10 Web API application containing a single giant `POST /api/orders` action inside `OrderController.cs`.

Requirements:

1. Generate approximately 300 lines of deliberately bad controller code.
2. Put business logic, EF Core database access, validation, pricing calculations and HTTP response handling inside one POST action.
3. Include customer validation and customer existence checks.
4. Include product existence and stock availability checks.
5. Include product pricing and order total calculations.
6. Include discount calculations and coupon validation.
7. Include order creation and inventory updates.
8. Include order audit logging.
9. Include four empty `catch { }` blocks that silently swallow exceptions.
10. Use synchronous EF Core database operations inside an async action.
11. Return generic `object` responses instead of properly typed ActionResult responses.
12. Include two subtle, realistic bugs:
   - An off-by-one error in stock validation or quantity calculation.
   - A null dereference caused by missing null validation.
13. Do not use separate service or repository classes.
14. Do not use dependency injection for business logic separation.
15. Do not include unit tests or integration tests.
16. Make sure all required entities, DbContext configurations and database tables exist so the original application compiles and runs.
17. Do not label or comment on the intentional bugs in the source code.
18. Preserve realistic order-processing business functionality.

The output should represent poorly maintained legacy code written by a developer, not artificially broken or non-compiling code.

Save the complete original controller as `original/OrderController.cs` without modifying it.

Also save this prompt as `PROMPT.md`.
