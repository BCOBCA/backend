# Remove unused tables

- User authorized removing BrandCategories, BrandCategoryMappings and PointExpirations after runtime reference audit.
- Remove their entities, configurations and DbSets. Preserve Categories, Brands, memberships, points, wallets and all existing migration history.
- Generate one forward migration: drop BrandCategoryMappings before its referenced BrandCategories; drop PointExpirations independently. Down recreates schema and foreign keys, not deleted records.
- Update the historical category schema test to cover Category itself. Verify the current model excludes only the three tables, matches the snapshot, and an isolated PostgreSQL migration up/down/up preserves the surrounding schema.
- Generate migration locally; do not implicitly deploy the backend or apply pending migrations to a shared database.
