using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RefreshTokenGraceMaterial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "grace_expires_at",
                schema: "platform_governance",
                table: "refresh_tokens",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "grace_token_ciphertext",
                schema: "platform_governance",
                table: "refresh_tokens",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_refresh_tokens_tenant_id_grace_expires_at",
                schema: "platform_governance",
                table: "refresh_tokens",
                columns: new[] { "tenant_id", "grace_expires_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_refresh_tokens_tenant_id_grace_expires_at",
                schema: "platform_governance",
                table: "refresh_tokens");

            migrationBuilder.DropColumn(
                name: "grace_expires_at",
                schema: "platform_governance",
                table: "refresh_tokens");

            migrationBuilder.DropColumn(
                name: "grace_token_ciphertext",
                schema: "platform_governance",
                table: "refresh_tokens");
        }
    }
}
