using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace Nexus.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKnowledgeBase : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "articles",
                schema: "nexus",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    body = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    state = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    search_vector = table.Column<NpgsqlTsVector>(type: "tsvector", nullable: true, computedColumnSql: "setweight(to_tsvector('simple', lower(title COLLATE \"und-x-icu\")), 'A') || to_tsvector('simple', lower(body COLLATE \"und-x-icu\"))", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_articles", x => x.id);
                    table.CheckConstraint("ck_articles_category", "category_id IS NULL OR department_id IS NOT NULL");
                    table.CheckConstraint("ck_articles_published_at", "(state = 'Published') = (published_at IS NOT NULL)");
                    table.CheckConstraint("ck_articles_state", "state IN ('Draft', 'Published')");
                    table.ForeignKey(
                        name: "fk_articles_departments_department_id",
                        column: x => x.department_id,
                        principalSchema: "nexus",
                        principalTable: "departments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_articles_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "nexus",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_articles_ticket_categories_category_id",
                        column: x => x.category_id,
                        principalSchema: "nexus",
                        principalTable: "ticket_categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_articles_users_author_id",
                        column: x => x.author_id,
                        principalSchema: "nexus",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_articles_author_id",
                schema: "nexus",
                table: "articles",
                column: "author_id");

            migrationBuilder.CreateIndex(
                name: "ix_articles_category_id",
                schema: "nexus",
                table: "articles",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_articles_department_id",
                schema: "nexus",
                table: "articles",
                column: "department_id");

            migrationBuilder.CreateIndex(
                name: "ix_articles_organization_id_updated_at",
                schema: "nexus",
                table: "articles",
                columns: new[] { "organization_id", "updated_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_articles_search_vector",
                schema: "nexus",
                table: "articles",
                column: "search_vector")
                .Annotation("Npgsql:IndexMethod", "gin");

            // The seeder gives permissions only to roles that it creates, so existing ones get the new one here.
            // Only roles that really receive it count as changed, for administrators who have one open. A new
            // database has no roles yet.
            migrationBuilder.Sql(
                """
                WITH granted AS (
                    INSERT INTO nexus.role_permissions (role_id, permission)
                    SELECT id, 'knowledge.manage' FROM nexus.roles WHERE name IN ('SuperAdmin', 'Admin', 'Manager', 'Agent')
                    ON CONFLICT DO NOTHING
                    RETURNING role_id)
                UPDATE nexus.roles SET version = version + 1 WHERE id IN (SELECT role_id FROM granted)
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM nexus.role_permissions WHERE permission = 'knowledge.manage'");

            migrationBuilder.DropTable(
                name: "articles",
                schema: "nexus");
        }
    }
}
