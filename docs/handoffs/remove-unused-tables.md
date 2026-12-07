# Remove unused database tables

- Removed BrandCategory, BrandCategoryMapping and PointExpiration entities/configurations and their DbSets after the user explicitly authorized removing the three unused tables.
- Forward migration drops BrandCategoryMappings, PointExpirations, then BrandCategories; historical migrations remain intact. No current runtime references remain. Model has 103 tables excluding EF history.
- Down recreates the tables, foreign keys and indexes; it does not restore deleted records. Categories, Brands, point/membership accounting and both wallet systems remain.
- Category schema regression now tests Category fields independently. UnusedTableRemovalTests validates absent mappings, snapshot alignment, exactly three DropTable operations and isolated PostgreSQL up/down/up with surrounding tables unchanged.
- Migration generated locally only. No shared/remote database update, deployment or commit was performed.

Migration: 20261207082131_RemoveUnusedBrandCategoriesAndPointExpirations.cs

Verification: 6 focused tests passed, including model/snapshot agreement, category/wallet model regressions and PostgreSQL migration up/down/up. Build and whitespace checks passed.
