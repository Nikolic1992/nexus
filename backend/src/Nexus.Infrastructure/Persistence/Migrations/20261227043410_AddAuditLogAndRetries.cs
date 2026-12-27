using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditLogAndRetries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_tickets_unassigned",
                schema: "nexus",
                table: "tickets");

            migrationBuilder.AddColumn<string>(
                name: "last_error",
                schema: "nexus",
                table: "outbox_messages",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "last_error",
                schema: "nexus",
                table: "automation_events",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "audit_log",
                schema: "nexus",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    entity_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    changes = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_log", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_tickets_open",
                schema: "nexus",
                table: "tickets",
                columns: new[] { "department_id", "team_id" },
                filter: "deleted_at IS NULL AND status NOT IN ('Resolved', 'Closed')");

            migrationBuilder.CreateIndex(
                name: "ix_sla_tracking_open",
                schema: "nexus",
                table: "sla_tracking",
                columns: new[] { "ticket_id", "due_at" },
                filter: "completed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_actor_id_occurred_at",
                schema: "nexus",
                table: "audit_log",
                columns: new[] { "actor_id", "occurred_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_entity_id_occurred_at",
                schema: "nexus",
                table: "audit_log",
                columns: new[] { "entity_id", "occurred_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_organization_id_occurred_at",
                schema: "nexus",
                table: "audit_log",
                columns: new[] { "organization_id", "occurred_at" },
                descending: new[] { false, true });

            // Entries can only be added. A mistake in the code, or a statement typed by hand, cannot rewrite them.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION nexus.refuse_audit_log_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Entries of the audit log cannot be changed or removed.' USING ERRCODE = 'insufficient_privilege';
                END $$;

                CREATE TRIGGER audit_log_is_append_only BEFORE UPDATE OR DELETE OR TRUNCATE ON nexus.audit_log
                    FOR EACH STATEMENT EXECUTE FUNCTION nexus.refuse_audit_log_change();
                """);

            // For roles that exist already. A new database gets them from the seeder.
            migrationBuilder.Sql(
                """
                INSERT INTO nexus.role_permissions (role_id, permission)
                SELECT r.id, p.permission FROM nexus.roles r CROSS JOIN (VALUES ('audit.read'), ('operations.manage')) p(permission)
                WHERE r.normalized_name IN ('ADMIN', 'SUPERADMIN')
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_log",
                schema: "nexus");

            migrationBuilder.Sql(
                """
                DROP FUNCTION nexus.refuse_audit_log_change();
                DELETE FROM nexus.role_permissions WHERE permission IN ('audit.read', 'operations.manage');
                """);

            migrationBuilder.DropIndex(
                name: "ix_tickets_open",
                schema: "nexus",
                table: "tickets");

            migrationBuilder.DropIndex(
                name: "ix_sla_tracking_open",
                schema: "nexus",
                table: "sla_tracking");

            migrationBuilder.DropColumn(
                name: "last_error",
                schema: "nexus",
                table: "outbox_messages");

            migrationBuilder.DropColumn(
                name: "last_error",
                schema: "nexus",
                table: "automation_events");

            migrationBuilder.CreateIndex(
                name: "ix_tickets_unassigned",
                schema: "nexus",
                table: "tickets",
                columns: new[] { "department_id", "priority", "created_at" },
                filter: "assignee_id IS NULL AND deleted_at IS NULL AND status NOT IN ('Resolved', 'Closed')");
        }
    }
}
