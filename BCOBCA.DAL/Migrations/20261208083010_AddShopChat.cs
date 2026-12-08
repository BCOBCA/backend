using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddShopChat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ChatConversations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BuyerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    BuyerLastReadMessageId = table.Column<Guid>(type: "uuid", nullable: true),
                    ShopLastReadMessageId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChatConversations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChatConversations_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChatConversations_Users_BuyerUserId",
                        column: x => x.BuyerUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ChatMessages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConversationId = table.Column<Guid>(type: "uuid", nullable: false),
                    SenderAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    SenderSide = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ClientMessageId = table.Column<Guid>(type: "uuid", nullable: false),
                    Text = table.Column<string>(type: "text", nullable: false),
                    Data = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChatMessages", x => x.Id);
                    table.CheckConstraint("CK_ChatMessages_Data", "jsonb_typeof(\"Data\") = 'object' AND jsonb_typeof(\"Data\"->'attachments') = 'array'");
                    table.CheckConstraint("CK_ChatMessages_SenderSide", "\"SenderSide\" IN ('BUYER', 'SHOP')");
                    table.ForeignKey(
                        name: "FK_ChatMessages_Accounts_SenderAccountId",
                        column: x => x.SenderAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChatMessages_ChatConversations_ConversationId",
                        column: x => x.ConversationId,
                        principalTable: "ChatConversations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChatConversations_BuyerLastReadMessageId",
                table: "ChatConversations",
                column: "BuyerLastReadMessageId");

            migrationBuilder.CreateIndex(
                name: "IX_ChatConversations_BuyerUserId_StoreId",
                table: "ChatConversations",
                columns: new[] { "BuyerUserId", "StoreId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChatConversations_ShopLastReadMessageId",
                table: "ChatConversations",
                column: "ShopLastReadMessageId");

            migrationBuilder.CreateIndex(
                name: "IX_ChatConversations_StoreId",
                table: "ChatConversations",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_ChatMessages_ConversationId_CreatedAt_Id",
                table: "ChatMessages",
                columns: new[] { "ConversationId", "CreatedAt", "Id" },
                descending: new[] { false, true, true })
                .Annotation("Npgsql:IndexInclude", new[] { "SenderSide" });

            migrationBuilder.CreateIndex(
                name: "IX_ChatMessages_ConversationId_SenderAccountId_ClientMessageId",
                table: "ChatMessages",
                columns: new[] { "ConversationId", "SenderAccountId", "ClientMessageId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChatMessages_SenderAccountId",
                table: "ChatMessages",
                column: "SenderAccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_ChatConversations_ChatMessages_BuyerLastReadMessageId",
                table: "ChatConversations",
                column: "BuyerLastReadMessageId",
                principalTable: "ChatMessages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ChatConversations_ChatMessages_ShopLastReadMessageId",
                table: "ChatConversations",
                column: "ShopLastReadMessageId",
                principalTable: "ChatMessages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ChatConversations_ChatMessages_BuyerLastReadMessageId",
                table: "ChatConversations");

            migrationBuilder.DropForeignKey(
                name: "FK_ChatConversations_ChatMessages_ShopLastReadMessageId",
                table: "ChatConversations");

            migrationBuilder.DropTable(
                name: "ChatMessages");

            migrationBuilder.DropTable(
                name: "ChatConversations");
        }
    }
}
