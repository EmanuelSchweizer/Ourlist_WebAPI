using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShoppingList_WebAPI.Migrations
{
    /// <inheritdoc />
    public partial class AddListInvites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "InviteExpiresAt",
                table: "ShoppingLists",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InviteTokenHash",
                table: "ShoppingLists",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShoppingLists_InviteTokenHash",
                table: "ShoppingLists",
                column: "InviteTokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ShoppingLists_InviteTokenHash",
                table: "ShoppingLists");

            migrationBuilder.DropColumn(
                name: "InviteExpiresAt",
                table: "ShoppingLists");

            migrationBuilder.DropColumn(
                name: "InviteTokenHash",
                table: "ShoppingLists");
        }
    }
}
