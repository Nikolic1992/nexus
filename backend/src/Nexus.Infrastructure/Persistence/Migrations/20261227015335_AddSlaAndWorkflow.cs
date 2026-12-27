using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSlaAndWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_ticket_history_action",
                schema: "nexus",
                table: "ticket_history");

            migrationBuilder.AlterColumn<Guid>(
                name: "actor_id",
                schema: "nexus",
                table: "ticket_history",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.CreateTable(
                name: "automation_events",
                schema: "nexus",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    target = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    before = table.Column<string>(type: "jsonb", nullable: true),
                    after = table.Column<string>(type: "jsonb", nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_automation_events", x => x.id);
                    table.CheckConstraint("ck_automation_events_kind", "kind IN ('TicketChanged', 'SlaApproaching', 'SlaBreached')");
                    table.CheckConstraint("ck_automation_events_target", "target IN ('FirstResponse', 'Resolution')");
                    table.ForeignKey(
                        name: "fk_automation_events_tickets_ticket_id",
                        column: x => x.ticket_id,
                        principalSchema: "nexus",
                        principalTable: "tickets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "business_hours",
                schema: "nexus",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    periods = table.Column<string>(type: "jsonb", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_business_hours", x => x.id);
                    table.ForeignKey(
                        name: "fk_business_hours_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "nexus",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "workflow_rules",
                schema: "nexus",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    priorities = table.Column<string>(type: "jsonb", nullable: false),
                    team_id = table.Column<Guid>(type: "uuid", nullable: true),
                    assignee_id = table.Column<Guid>(type: "uuid", nullable: true),
                    set_priority = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_workflow_rules", x => x.id);
                    table.CheckConstraint("ck_workflow_rules_set_priority", "set_priority IN ('Critical', 'High', 'Medium', 'Low')");
                    table.ForeignKey(
                        name: "fk_workflow_rules_departments_department_id",
                        column: x => x.department_id,
                        principalSchema: "nexus",
                        principalTable: "departments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_workflow_rules_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "nexus",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_workflow_rules_teams_team_id",
                        column: x => x.team_id,
                        principalSchema: "nexus",
                        principalTable: "teams",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_workflow_rules_ticket_categories_category_id",
                        column: x => x.category_id,
                        principalSchema: "nexus",
                        principalTable: "ticket_categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_workflow_rules_users_assignee_id",
                        column: x => x.assignee_id,
                        principalSchema: "nexus",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "business_holidays",
                schema: "nexus",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_hours_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_business_holidays", x => x.id);
                    table.ForeignKey(
                        name: "fk_business_holidays_business_hours_business_hours_id",
                        column: x => x.business_hours_id,
                        principalSchema: "nexus",
                        principalTable: "business_hours",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "sla_policies",
                schema: "nexus",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    business_hours_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    warning_percent = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sla_policies", x => x.id);
                    table.ForeignKey(
                        name: "fk_sla_policies_business_hours_business_hours_id",
                        column: x => x.business_hours_id,
                        principalSchema: "nexus",
                        principalTable: "business_hours",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sla_policies_departments_department_id",
                        column: x => x.department_id,
                        principalSchema: "nexus",
                        principalTable: "departments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sla_policies_organizations_organization_id",
                        column: x => x.organization_id,
                        principalSchema: "nexus",
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sla_tracking",
                schema: "nexus",
                columns: table => new
                {
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    business_hours_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target = table.Column<TimeSpan>(type: "interval", nullable: false),
                    warning_percent = table.Column<int>(type: "integer", nullable: false),
                    consumed = table.Column<TimeSpan>(type: "interval", nullable: false),
                    running_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    paused_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    warn_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    warned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    breached_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sla_tracking", x => new { x.ticket_id, x.kind });
                    table.CheckConstraint("ck_sla_tracking_kind", "kind IN ('FirstResponse', 'Resolution')");
                    table.ForeignKey(
                        name: "fk_sla_tracking_business_hours_business_hours_id",
                        column: x => x.business_hours_id,
                        principalSchema: "nexus",
                        principalTable: "business_hours",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_sla_tracking_tickets_ticket_id",
                        column: x => x.ticket_id,
                        principalSchema: "nexus",
                        principalTable: "tickets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "workflow_executions",
                schema: "nexus",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    rule_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    detail = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_workflow_executions", x => x.id);
                    table.CheckConstraint("ck_workflow_executions_outcome", "outcome IN ('Applied', 'Unchanged', 'Failed')");
                    table.ForeignKey(
                        name: "fk_workflow_executions_tickets_ticket_id",
                        column: x => x.ticket_id,
                        principalSchema: "nexus",
                        principalTable: "tickets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_workflow_executions_workflow_rules_rule_id",
                        column: x => x.rule_id,
                        principalSchema: "nexus",
                        principalTable: "workflow_rules",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "escalation_rules",
                schema: "nexus",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    policy_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    trigger = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    team_id = table.Column<Guid>(type: "uuid", nullable: true),
                    priority = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_escalation_rules", x => x.id);
                    table.CheckConstraint("ck_escalation_rules_kind", "kind IN ('FirstResponse', 'Resolution')");
                    table.CheckConstraint("ck_escalation_rules_priority", "priority IN ('Critical', 'High', 'Medium', 'Low')");
                    table.CheckConstraint("ck_escalation_rules_trigger", "trigger IN ('Approaching', 'Breached')");
                    table.ForeignKey(
                        name: "fk_escalation_rules_sla_policies_policy_id",
                        column: x => x.policy_id,
                        principalSchema: "nexus",
                        principalTable: "sla_policies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_escalation_rules_teams_team_id",
                        column: x => x.team_id,
                        principalSchema: "nexus",
                        principalTable: "teams",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sla_targets",
                schema: "nexus",
                columns: table => new
                {
                    policy_id = table.Column<Guid>(type: "uuid", nullable: false),
                    priority = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    first_response_minutes = table.Column<int>(type: "integer", nullable: true),
                    resolution_minutes = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sla_targets", x => new { x.policy_id, x.priority });
                    table.CheckConstraint("ck_sla_targets_priority", "priority IN ('Critical', 'High', 'Medium', 'Low')");
                    table.ForeignKey(
                        name: "fk_sla_targets_sla_policies_policy_id",
                        column: x => x.policy_id,
                        principalSchema: "nexus",
                        principalTable: "sla_policies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_ticket_history_action",
                schema: "nexus",
                table: "ticket_history",
                sql: "action IN ('Created', 'Edited', 'PriorityChanged', 'AssignmentChanged', 'StatusChanged', 'CommentAdded', 'AttachmentAdded', 'RelatedTicketAdded', 'RelatedTicketRemoved', 'Deleted', 'SlaApproaching', 'SlaBreached', 'Escalated', 'RuleApplied', 'AutomationFailed')");

            migrationBuilder.CreateIndex(
                name: "ix_automation_events_next_attempt_at",
                schema: "nexus",
                table: "automation_events",
                column: "next_attempt_at",
                filter: "failed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_automation_events_ticket_id",
                schema: "nexus",
                table: "automation_events",
                column: "ticket_id");

            migrationBuilder.CreateIndex(
                name: "ix_business_holidays_business_hours_id_date",
                schema: "nexus",
                table: "business_holidays",
                columns: new[] { "business_hours_id", "date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_business_hours_organization_id_name",
                schema: "nexus",
                table: "business_hours",
                columns: new[] { "organization_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_escalation_rules_policy_id",
                schema: "nexus",
                table: "escalation_rules",
                column: "policy_id");

            migrationBuilder.CreateIndex(
                name: "ix_escalation_rules_team_id",
                schema: "nexus",
                table: "escalation_rules",
                column: "team_id");

            migrationBuilder.CreateIndex(
                name: "ix_sla_policies_business_hours_id",
                schema: "nexus",
                table: "sla_policies",
                column: "business_hours_id");

            migrationBuilder.CreateIndex(
                name: "ix_sla_policies_department_id",
                schema: "nexus",
                table: "sla_policies",
                column: "department_id");

            migrationBuilder.CreateIndex(
                name: "ix_sla_policies_organization_id_department_id",
                schema: "nexus",
                table: "sla_policies",
                columns: new[] { "organization_id", "department_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_sla_policies_organization_id_name",
                schema: "nexus",
                table: "sla_policies",
                columns: new[] { "organization_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sla_tracking_business_hours_id",
                schema: "nexus",
                table: "sla_tracking",
                column: "business_hours_id");

            migrationBuilder.CreateIndex(
                name: "ix_sla_tracking_due",
                schema: "nexus",
                table: "sla_tracking",
                column: "due_at",
                filter: "completed_at IS NULL AND breached_at IS NULL AND due_at IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_sla_tracking_warn",
                schema: "nexus",
                table: "sla_tracking",
                column: "warn_at",
                filter: "completed_at IS NULL AND breached_at IS NULL AND warned_at IS NULL AND warn_at IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_workflow_executions_event_id_rule_id",
                schema: "nexus",
                table: "workflow_executions",
                columns: new[] { "event_id", "rule_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_workflow_executions_rule_id_occurred_at",
                schema: "nexus",
                table: "workflow_executions",
                columns: new[] { "rule_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_workflow_executions_ticket_id",
                schema: "nexus",
                table: "workflow_executions",
                column: "ticket_id");

            migrationBuilder.CreateIndex(
                name: "ix_workflow_rules_assignee_id",
                schema: "nexus",
                table: "workflow_rules",
                column: "assignee_id");

            migrationBuilder.CreateIndex(
                name: "ix_workflow_rules_category_id",
                schema: "nexus",
                table: "workflow_rules",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_workflow_rules_department_id",
                schema: "nexus",
                table: "workflow_rules",
                column: "department_id");

            migrationBuilder.CreateIndex(
                name: "ix_workflow_rules_organization_id_name",
                schema: "nexus",
                table: "workflow_rules",
                columns: new[] { "organization_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_workflow_rules_team_id",
                schema: "nexus",
                table: "workflow_rules",
                column: "team_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "automation_events",
                schema: "nexus");

            migrationBuilder.DropTable(
                name: "business_holidays",
                schema: "nexus");

            migrationBuilder.DropTable(
                name: "escalation_rules",
                schema: "nexus");

            migrationBuilder.DropTable(
                name: "sla_targets",
                schema: "nexus");

            migrationBuilder.DropTable(
                name: "sla_tracking",
                schema: "nexus");

            migrationBuilder.DropTable(
                name: "workflow_executions",
                schema: "nexus");

            migrationBuilder.DropTable(
                name: "sla_policies",
                schema: "nexus");

            migrationBuilder.DropTable(
                name: "workflow_rules",
                schema: "nexus");

            migrationBuilder.DropTable(
                name: "business_hours",
                schema: "nexus");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ticket_history_action",
                schema: "nexus",
                table: "ticket_history");

            migrationBuilder.AlterColumn<Guid>(
                name: "actor_id",
                schema: "nexus",
                table: "ticket_history",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_ticket_history_action",
                schema: "nexus",
                table: "ticket_history",
                sql: "action IN ('Created', 'Edited', 'PriorityChanged', 'AssignmentChanged', 'StatusChanged', 'CommentAdded', 'AttachmentAdded', 'RelatedTicketAdded', 'RelatedTicketRemoved', 'Deleted')");
        }
    }
}
