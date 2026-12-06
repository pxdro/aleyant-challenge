# Aleyant catalog challenge

Bob manages the online catalog of a commercial printing company.
He reorganizes the catalog as product lines and promotions change.
Customers browse the same catalog in the storefront.

Bob can create, rename, move, and delete categories.
Category names are globally unique.
Each category can have at most one parent and can have multiple children.
The hierarchy has at most 10 levels.
Bob can create, edit, move, and remove products within the category hierarchy.

Customers can browse the live category tree in a responsive storefront, select one or more categories to filter products, and open full product details in a dialog or side panel.
The sample catalog in the challenge brief provides the starting data.

The brief requires ASP.NET Core on .NET 10 and a relational database.
It prefers SQL Server and Vue, with PostgreSQL and React or Angular as permitted alternatives.
Pedro prefers established libraries within the recommended stack, with EF Core and a UI component library as candidates.
The repository includes automated tests for the critical behavior, repeatable local setup instructions, and the documented trade-offs, scope cuts, and use of AI.

The agent's acceptance evidence includes moving a seeded product in the admin and verifying its placement through the storefront filters.
Final acceptance requires Pedro to run the app from the repository instructions, use the complete workflow, and approve it.

Repository deliverables are written in English.
