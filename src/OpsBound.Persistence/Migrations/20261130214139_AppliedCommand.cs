using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpsBound.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AppliedCommand : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AppliedCommands",
                columns: table => new
                {
                    CommandId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ApprovalId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CommandName = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Sku = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Qty = table.Column<int>(type: "integer", nullable: false),
                    AppliedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppliedCommands", x => x.CommandId);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppliedCommands");
        }
    }
}
