using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNotificationsAndAdministration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "nexus",
                table: "users",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "nexus",
                table: "ticket_categories",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "nexus",
                table: "teams",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "nexus",
                table: "roles",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "nexus",
                table: "organizations",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "nexus",
                table: "departments",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            // Events from before the update are history. They still go to the audit log, but nobody is notified
            // about them (ADR 0010).
            migrationBuilder.Sql(
                """
                UPDATE nexus.outbox_messages SET payload = payload || '{"isPast": true}'::jsonb WHERE processed_at IS NULL
                """);

            migrationBuilder.CreateTable(
                name: "notification_preferences",
                schema: "nexus",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    channel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notification_preferences", x => new { x.user_id, x.channel, x.kind });
                    table.CheckConstraint("ck_notification_preferences_channel", "channel IN ('InApp')");
                    table.CheckConstraint("ck_notification_preferences_kind", "kind IN ('Assigned', 'PriorityChanged', 'Commented', 'Mentioned', 'SlaApproaching', 'SlaBreached', 'Resolved')");
                    table.ForeignKey(
                        name: "fk_notification_preferences_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "nexus",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "notifications",
                schema: "nexus",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    is_internal = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notifications", x => x.id);
                    table.CheckConstraint("ck_notifications_kind", "kind IN ('Assigned', 'PriorityChanged', 'Commented', 'Mentioned', 'SlaApproaching', 'SlaBreached', 'Resolved')");
                    table.ForeignKey(
                        name: "fk_notifications_ticket_history_event_id",
                        column: x => x.event_id,
                        principalSchema: "nexus",
                        principalTable: "ticket_history",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_notifications_tickets_ticket_id",
                        column: x => x.ticket_id,
                        principalSchema: "nexus",
                        principalTable: "tickets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_notifications_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "nexus",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ticket_mentions",
                schema: "nexus",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ticket_mentions", x => new { x.event_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_ticket_mentions_ticket_history_event_id",
                        column: x => x.event_id,
                        principalSchema: "nexus",
                        principalTable: "ticket_history",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_ticket_mentions_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "nexus",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_notifications_created_at",
                schema: "nexus",
                table: "notifications",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_notifications_event_id_user_id",
                schema: "nexus",
                table: "notifications",
                columns: new[] { "event_id", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_notifications_ticket_id",
                schema: "nexus",
                table: "notifications",
                column: "ticket_id");

            migrationBuilder.CreateIndex(
                name: "ix_notifications_unread",
                schema: "nexus",
                table: "notifications",
                columns: new[] { "user_id", "created_at" },
                descending: new[] { false, true },
                filter: "read_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_notifications_user_id_created_at",
                schema: "nexus",
                table: "notifications",
                columns: new[] { "user_id", "created_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_ticket_mentions_user_id",
                schema: "nexus",
                table: "ticket_mentions",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "notification_preferences",
                schema: "nexus");

            migrationBuilder.DropTable(
                name: "notifications",
                schema: "nexus");

            migrationBuilder.DropTable(
                name: "ticket_mentions",
                schema: "nexus");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "nexus",
                table: "users");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "nexus",
                table: "ticket_categories");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "nexus",
                table: "teams");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "nexus",
                table: "roles");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "nexus",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "nexus",
                table: "departments");
        }
    }
}
