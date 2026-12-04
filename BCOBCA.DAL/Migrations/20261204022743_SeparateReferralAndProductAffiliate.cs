using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class SeparateReferralAndProductAffiliate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AffiliateCommissions_OrderItemId",
                table: "AffiliateCommissions");

            migrationBuilder.DropIndex(
                name: "IX_AffiliateAttributions_OrderId",
                table: "AffiliateAttributions");

            migrationBuilder.AddColumn<Guid>(
                name: "ReferralRewardGrantId",
                table: "Vouchers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RewardOwnerUserId",
                table: "Vouchers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RewardTemplateId",
                table: "Vouchers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RewardUnitIndex",
                table: "Vouchers",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AffiliateRevision",
                table: "Stores",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "AffiliateSuspended",
                table: "Stores",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "AffiliateSuspensionReason",
                table: "Stores",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<decimal>(
                name: "RefundedShopAffiliateAmount",
                table: "SellerSettlements",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ShopAffiliateAmount",
                table: "SellerSettlements",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AffiliateJoinedAt",
                table: "Products",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AffiliateRevision",
                table: "Products",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "AffiliateShopRate",
                table: "Products",
                type: "numeric(7,4)",
                precision: 7,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AffiliateSuspended",
                table: "Products",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "AffiliateSuspensionReason",
                table: "Products",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "AffiliateV2Enabled",
                table: "Products",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "AffiliateBaseSnapshot",
                table: "OrderItems",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AffiliateCapturedAt",
                table: "OrderItems",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AffiliateLinkIdSnapshot",
                table: "OrderItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "AffiliatePlatformAmountSnapshot",
                table: "OrderItems",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "AffiliatePlatformRateSnapshot",
                table: "OrderItems",
                type: "numeric(7,4)",
                precision: 7,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "AffiliatePolicyVersion",
                table: "OrderItems",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "LEGACY");

            migrationBuilder.AddColumn<Guid>(
                name: "AffiliateProfileIdSnapshot",
                table: "OrderItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "AffiliateShopAmountSnapshot",
                table: "OrderItems",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "AffiliateShopRateSnapshot",
                table: "OrderItems",
                type: "numeric(7,4)",
                precision: 7,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "AffiliateSponsorshipIdSnapshot",
                table: "OrderItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AffiliateVisitIdSnapshot",
                table: "OrderItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TrackingSessionId",
                table: "AffiliateVisits",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "QualifiedOrderId",
                table: "AffiliateReferrals",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "QualifiedPeriodId",
                table: "AffiliateReferrals",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewReason",
                table: "AffiliateReferrals",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReviewedAt",
                table: "AffiliateReferrals",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PlatformCommissionAmount",
                table: "AffiliateCommissions",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "PolicyVersion",
                table: "AffiliateCommissions",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "LEGACY");

            migrationBuilder.AddColumn<decimal>(
                name: "ReversedPlatformAmount",
                table: "AffiliateCommissions",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ReversedShopAmount",
                table: "AffiliateCommissions",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ShopCommissionAmount",
                table: "AffiliateCommissions",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "SponsorshipId",
                table: "AffiliateCommissions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AffiliateVisitId",
                table: "AffiliateAttributions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OrderItemId",
                table: "AffiliateAttributions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AffiliateSelections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    AddedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RemovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AffiliateSelections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AffiliateSelections_AffiliateProfiles_AffiliateProfileId",
                        column: x => x.AffiliateProfileId,
                        principalTable: "AffiliateProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AffiliateSelections_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AffiliateSponsorships",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Scope = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    Budget = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CommittedAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    SettledAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ReleasedAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    PerOrderCap = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Priority = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AffiliateSponsorships", x => x.Id);
                    table.CheckConstraint("CK_AffiliateSponsorships_Amounts", "\"Rate\" > 0 AND \"Rate\" <= 0.10 AND \"Budget\" >= 0 AND \"CommittedAmount\" >= 0 AND \"SettledAmount\" >= 0 AND \"CommittedAmount\" + \"SettledAmount\" <= \"Budget\" AND (\"PerOrderCap\" IS NULL OR \"PerOrderCap\" >= 0) AND \"EndsAt\" > \"StartsAt\"");
                });

            migrationBuilder.CreateTable(
                name: "AffiliateTrackingSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AffiliateTrackingSessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AffiliateTrackingSessions_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReferralPeriods",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Month = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ConfigurationJson = table.Column<string>(type: "jsonb", nullable: false),
                    VoucherSnapshotsJson = table.Column<string>(type: "jsonb", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReferralPeriods", x => x.Id);
                    table.CheckConstraint("CK_ReferralPeriods_Range", "\"StartsAt\" < \"EndsAt\"");
                });

            migrationBuilder.CreateTable(
                name: "AffiliateBudgetEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SponsorshipId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Reference = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AffiliateBudgetEntries", x => x.Id);
                    table.CheckConstraint("CK_AffiliateBudgetEntries_Amount", "\"Amount\" >= 0");
                    table.ForeignKey(
                        name: "FK_AffiliateBudgetEntries_AffiliateSponsorships_SponsorshipId",
                        column: x => x.SponsorshipId,
                        principalTable: "AffiliateSponsorships",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AffiliateBudgetEntries_OrderItems_OrderItemId",
                        column: x => x.OrderItemId,
                        principalTable: "OrderItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AffiliateSponsorshipTargets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SponsorshipId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: true),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: true),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AffiliateSponsorshipTargets", x => x.Id);
                    table.CheckConstraint("CK_AffiliateSponsorshipTargets_OneTarget", "num_nonnulls(\"ProductId\", \"StoreId\", \"CategoryId\") = 1");
                    table.ForeignKey(
                        name: "FK_AffiliateSponsorshipTargets_AffiliateSponsorships_Sponsorsh~",
                        column: x => x.SponsorshipId,
                        principalTable: "AffiliateSponsorships",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AffiliateSponsorshipTargets_Categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AffiliateSponsorshipTargets_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AffiliateSponsorshipTargets_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReferralParticipants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    JoinedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReferralParticipants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReferralParticipants_ReferralPeriods_PeriodId",
                        column: x => x.PeriodId,
                        principalTable: "ReferralPeriods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReferralParticipants_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReferralResults",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    SuccessfulReferrals = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    AchievedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SnapshotJson = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReferralResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReferralResults_ReferralPeriods_PeriodId",
                        column: x => x.PeriodId,
                        principalTable: "ReferralPeriods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReferralResults_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReferralRewardGrants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ResultId = table.Column<Guid>(type: "uuid", nullable: false),
                    VoucherTemplateId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    RewardJson = table.Column<string>(type: "jsonb", nullable: false),
                    VoucherSnapshotJson = table.Column<string>(type: "jsonb", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    Error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReferralRewardGrants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReferralRewardGrants_ReferralPeriods_PeriodId",
                        column: x => x.PeriodId,
                        principalTable: "ReferralPeriods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReferralRewardGrants_ReferralResults_ResultId",
                        column: x => x.ResultId,
                        principalTable: "ReferralResults",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReferralRewardGrants_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReferralRewardGrants_Vouchers_VoucherTemplateId",
                        column: x => x.VoucherTemplateId,
                        principalTable: "Vouchers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Vouchers_ReferralRewardGrantId_RewardUnitIndex",
                table: "Vouchers",
                columns: new[] { "ReferralRewardGrantId", "RewardUnitIndex" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vouchers_RewardOwnerUserId",
                table: "Vouchers",
                column: "RewardOwnerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Vouchers_RewardTemplateId",
                table: "Vouchers",
                column: "RewardTemplateId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Products_AffiliateV2Rate",
                table: "Products",
                sql: "NOT \"AffiliateV2Enabled\" OR (\"AffiliateShopRate\" IS NOT NULL AND \"AffiliateShopRate\" > 0 AND \"AffiliateShopRate\" <= 0.15)");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItems_AffiliateLinkIdSnapshot",
                table: "OrderItems",
                column: "AffiliateLinkIdSnapshot");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItems_AffiliateProfileIdSnapshot",
                table: "OrderItems",
                column: "AffiliateProfileIdSnapshot");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItems_AffiliateSponsorshipIdSnapshot",
                table: "OrderItems",
                column: "AffiliateSponsorshipIdSnapshot");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItems_AffiliateVisitIdSnapshot",
                table: "OrderItems",
                column: "AffiliateVisitIdSnapshot");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OrderItems_AffiliateV2Funding",
                table: "OrderItems",
                sql: "\"AffiliatePolicyVersion\" <> 'PRODUCT_AFFILIATE_V2' OR (\"AffiliateBaseSnapshot\" >= 0 AND \"AffiliateShopRateSnapshot\" BETWEEN 0 AND 0.15 AND \"AffiliatePlatformRateSnapshot\" BETWEEN 0 AND 0.10 AND \"AffiliateShopAmountSnapshot\" >= 0 AND \"AffiliatePlatformAmountSnapshot\" >= 0 AND \"AffiliateCommissionAmountSnapshot\" = \"AffiliateShopAmountSnapshot\" + \"AffiliatePlatformAmountSnapshot\" AND \"AffiliateCommissionRateSnapshot\" = \"AffiliateShopRateSnapshot\" + \"AffiliatePlatformRateSnapshot\")");

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateVisits_TrackingSessionId_CreatedAt",
                table: "AffiliateVisits",
                columns: new[] { "TrackingSessionId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateReferrals_QualifiedOrderId",
                table: "AffiliateReferrals",
                column: "QualifiedOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateReferrals_QualifiedPeriodId_ReferrerUserId_Qualifi~",
                table: "AffiliateReferrals",
                columns: new[] { "QualifiedPeriodId", "ReferrerUserId", "QualifiedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateCommissions_OrderItemId",
                table: "AffiliateCommissions",
                column: "OrderItemId",
                unique: true,
                filter: "\"PolicyVersion\" = 'PRODUCT_AFFILIATE_V2'");

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateCommissions_SponsorshipId",
                table: "AffiliateCommissions",
                column: "SponsorshipId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AffiliateCommissions_V2Funding",
                table: "AffiliateCommissions",
                sql: "\"PolicyVersion\" <> 'PRODUCT_AFFILIATE_V2' OR (\"ShopCommissionAmount\" >= 0 AND \"PlatformCommissionAmount\" >= 0 AND \"CommissionAmount\" = \"ShopCommissionAmount\" + \"PlatformCommissionAmount\" AND \"ReversedShopAmount\" BETWEEN 0 AND \"ShopCommissionAmount\" AND \"ReversedPlatformAmount\" BETWEEN 0 AND \"PlatformCommissionAmount\" AND \"ReversedAmount\" = \"ReversedShopAmount\" + \"ReversedPlatformAmount\")");

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateAttributions_AffiliateVisitId",
                table: "AffiliateAttributions",
                column: "AffiliateVisitId");

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateAttributions_OrderId",
                table: "AffiliateAttributions",
                column: "OrderId",
                unique: true,
                filter: "\"OrderItemId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateAttributions_OrderItemId",
                table: "AffiliateAttributions",
                column: "OrderItemId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateBudgetEntries_OrderItemId",
                table: "AffiliateBudgetEntries",
                column: "OrderItemId");

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateBudgetEntries_Reference",
                table: "AffiliateBudgetEntries",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateBudgetEntries_SponsorshipId_OrderItemId",
                table: "AffiliateBudgetEntries",
                columns: new[] { "SponsorshipId", "OrderItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateSelections_AffiliateProfileId_ProductId",
                table: "AffiliateSelections",
                columns: new[] { "AffiliateProfileId", "ProductId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateSelections_ProductId",
                table: "AffiliateSelections",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateSponsorships_Status_StartsAt_EndsAt",
                table: "AffiliateSponsorships",
                columns: new[] { "Status", "StartsAt", "EndsAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateSponsorshipTargets_CategoryId",
                table: "AffiliateSponsorshipTargets",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateSponsorshipTargets_ProductId",
                table: "AffiliateSponsorshipTargets",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateSponsorshipTargets_SponsorshipId_CategoryId",
                table: "AffiliateSponsorshipTargets",
                columns: new[] { "SponsorshipId", "CategoryId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateSponsorshipTargets_SponsorshipId_ProductId",
                table: "AffiliateSponsorshipTargets",
                columns: new[] { "SponsorshipId", "ProductId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateSponsorshipTargets_SponsorshipId_StoreId",
                table: "AffiliateSponsorshipTargets",
                columns: new[] { "SponsorshipId", "StoreId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateSponsorshipTargets_StoreId",
                table: "AffiliateSponsorshipTargets",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateTrackingSessions_ExpiresAt",
                table: "AffiliateTrackingSessions",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateTrackingSessions_TokenHash",
                table: "AffiliateTrackingSessions",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateTrackingSessions_UserId",
                table: "AffiliateTrackingSessions",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_ReferralParticipants_PeriodId_UserId",
                table: "ReferralParticipants",
                columns: new[] { "PeriodId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReferralParticipants_UserId",
                table: "ReferralParticipants",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_ReferralPeriods_Month",
                table: "ReferralPeriods",
                column: "Month",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReferralResults_PeriodId_Position",
                table: "ReferralResults",
                columns: new[] { "PeriodId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReferralResults_PeriodId_UserId",
                table: "ReferralResults",
                columns: new[] { "PeriodId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReferralResults_UserId",
                table: "ReferralResults",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_ReferralRewardGrants_PeriodId_UserId_Type",
                table: "ReferralRewardGrants",
                columns: new[] { "PeriodId", "UserId", "Type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReferralRewardGrants_ResultId",
                table: "ReferralRewardGrants",
                column: "ResultId");

            migrationBuilder.CreateIndex(
                name: "IX_ReferralRewardGrants_Status_CreatedAt",
                table: "ReferralRewardGrants",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ReferralRewardGrants_UserId",
                table: "ReferralRewardGrants",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_ReferralRewardGrants_VoucherTemplateId",
                table: "ReferralRewardGrants",
                column: "VoucherTemplateId");

            migrationBuilder.AddForeignKey(
                name: "FK_AffiliateAttributions_AffiliateVisits_AffiliateVisitId",
                table: "AffiliateAttributions",
                column: "AffiliateVisitId",
                principalTable: "AffiliateVisits",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AffiliateAttributions_OrderItems_OrderItemId",
                table: "AffiliateAttributions",
                column: "OrderItemId",
                principalTable: "OrderItems",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AffiliateCommissions_AffiliateSponsorships_SponsorshipId",
                table: "AffiliateCommissions",
                column: "SponsorshipId",
                principalTable: "AffiliateSponsorships",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AffiliateReferrals_Orders_QualifiedOrderId",
                table: "AffiliateReferrals",
                column: "QualifiedOrderId",
                principalTable: "Orders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AffiliateReferrals_ReferralPeriods_QualifiedPeriodId",
                table: "AffiliateReferrals",
                column: "QualifiedPeriodId",
                principalTable: "ReferralPeriods",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AffiliateVisits_AffiliateTrackingSessions_TrackingSessionId",
                table: "AffiliateVisits",
                column: "TrackingSessionId",
                principalTable: "AffiliateTrackingSessions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OrderItems_AffiliateLinks_AffiliateLinkIdSnapshot",
                table: "OrderItems",
                column: "AffiliateLinkIdSnapshot",
                principalTable: "AffiliateLinks",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OrderItems_AffiliateProfiles_AffiliateProfileIdSnapshot",
                table: "OrderItems",
                column: "AffiliateProfileIdSnapshot",
                principalTable: "AffiliateProfiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OrderItems_AffiliateSponsorships_AffiliateSponsorshipIdSnap~",
                table: "OrderItems",
                column: "AffiliateSponsorshipIdSnapshot",
                principalTable: "AffiliateSponsorships",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OrderItems_AffiliateVisits_AffiliateVisitIdSnapshot",
                table: "OrderItems",
                column: "AffiliateVisitIdSnapshot",
                principalTable: "AffiliateVisits",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Vouchers_ReferralRewardGrants_ReferralRewardGrantId",
                table: "Vouchers",
                column: "ReferralRewardGrantId",
                principalTable: "ReferralRewardGrants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Vouchers_Users_RewardOwnerUserId",
                table: "Vouchers",
                column: "RewardOwnerUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Vouchers_Vouchers_RewardTemplateId",
                table: "Vouchers",
                column: "RewardTemplateId",
                principalTable: "Vouchers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AffiliateAttributions_AffiliateVisits_AffiliateVisitId",
                table: "AffiliateAttributions");

            migrationBuilder.DropForeignKey(
                name: "FK_AffiliateAttributions_OrderItems_OrderItemId",
                table: "AffiliateAttributions");

            migrationBuilder.DropForeignKey(
                name: "FK_AffiliateCommissions_AffiliateSponsorships_SponsorshipId",
                table: "AffiliateCommissions");

            migrationBuilder.DropForeignKey(
                name: "FK_AffiliateReferrals_Orders_QualifiedOrderId",
                table: "AffiliateReferrals");

            migrationBuilder.DropForeignKey(
                name: "FK_AffiliateReferrals_ReferralPeriods_QualifiedPeriodId",
                table: "AffiliateReferrals");

            migrationBuilder.DropForeignKey(
                name: "FK_AffiliateVisits_AffiliateTrackingSessions_TrackingSessionId",
                table: "AffiliateVisits");

            migrationBuilder.DropForeignKey(
                name: "FK_OrderItems_AffiliateLinks_AffiliateLinkIdSnapshot",
                table: "OrderItems");

            migrationBuilder.DropForeignKey(
                name: "FK_OrderItems_AffiliateProfiles_AffiliateProfileIdSnapshot",
                table: "OrderItems");

            migrationBuilder.DropForeignKey(
                name: "FK_OrderItems_AffiliateSponsorships_AffiliateSponsorshipIdSnap~",
                table: "OrderItems");

            migrationBuilder.DropForeignKey(
                name: "FK_OrderItems_AffiliateVisits_AffiliateVisitIdSnapshot",
                table: "OrderItems");

            migrationBuilder.DropForeignKey(
                name: "FK_Vouchers_ReferralRewardGrants_ReferralRewardGrantId",
                table: "Vouchers");

            migrationBuilder.DropForeignKey(
                name: "FK_Vouchers_Users_RewardOwnerUserId",
                table: "Vouchers");

            migrationBuilder.DropForeignKey(
                name: "FK_Vouchers_Vouchers_RewardTemplateId",
                table: "Vouchers");

            migrationBuilder.DropTable(
                name: "AffiliateBudgetEntries");

            migrationBuilder.DropTable(
                name: "AffiliateSelections");

            migrationBuilder.DropTable(
                name: "AffiliateSponsorshipTargets");

            migrationBuilder.DropTable(
                name: "AffiliateTrackingSessions");

            migrationBuilder.DropTable(
                name: "ReferralParticipants");

            migrationBuilder.DropTable(
                name: "ReferralRewardGrants");

            migrationBuilder.DropTable(
                name: "AffiliateSponsorships");

            migrationBuilder.DropTable(
                name: "ReferralResults");

            migrationBuilder.DropTable(
                name: "ReferralPeriods");

            migrationBuilder.DropIndex(
                name: "IX_Vouchers_ReferralRewardGrantId_RewardUnitIndex",
                table: "Vouchers");

            migrationBuilder.DropIndex(
                name: "IX_Vouchers_RewardOwnerUserId",
                table: "Vouchers");

            migrationBuilder.DropIndex(
                name: "IX_Vouchers_RewardTemplateId",
                table: "Vouchers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Products_AffiliateV2Rate",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_OrderItems_AffiliateLinkIdSnapshot",
                table: "OrderItems");

            migrationBuilder.DropIndex(
                name: "IX_OrderItems_AffiliateProfileIdSnapshot",
                table: "OrderItems");

            migrationBuilder.DropIndex(
                name: "IX_OrderItems_AffiliateSponsorshipIdSnapshot",
                table: "OrderItems");

            migrationBuilder.DropIndex(
                name: "IX_OrderItems_AffiliateVisitIdSnapshot",
                table: "OrderItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OrderItems_AffiliateV2Funding",
                table: "OrderItems");

            migrationBuilder.DropIndex(
                name: "IX_AffiliateVisits_TrackingSessionId_CreatedAt",
                table: "AffiliateVisits");

            migrationBuilder.DropIndex(
                name: "IX_AffiliateReferrals_QualifiedOrderId",
                table: "AffiliateReferrals");

            migrationBuilder.DropIndex(
                name: "IX_AffiliateReferrals_QualifiedPeriodId_ReferrerUserId_Qualifi~",
                table: "AffiliateReferrals");

            migrationBuilder.DropIndex(
                name: "IX_AffiliateCommissions_OrderItemId",
                table: "AffiliateCommissions");

            migrationBuilder.DropIndex(
                name: "IX_AffiliateCommissions_SponsorshipId",
                table: "AffiliateCommissions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AffiliateCommissions_V2Funding",
                table: "AffiliateCommissions");

            migrationBuilder.DropIndex(
                name: "IX_AffiliateAttributions_AffiliateVisitId",
                table: "AffiliateAttributions");

            migrationBuilder.DropIndex(
                name: "IX_AffiliateAttributions_OrderId",
                table: "AffiliateAttributions");

            migrationBuilder.DropIndex(
                name: "IX_AffiliateAttributions_OrderItemId",
                table: "AffiliateAttributions");

            migrationBuilder.DropColumn(
                name: "ReferralRewardGrantId",
                table: "Vouchers");

            migrationBuilder.DropColumn(
                name: "RewardOwnerUserId",
                table: "Vouchers");

            migrationBuilder.DropColumn(
                name: "RewardTemplateId",
                table: "Vouchers");

            migrationBuilder.DropColumn(
                name: "RewardUnitIndex",
                table: "Vouchers");

            migrationBuilder.DropColumn(
                name: "AffiliateRevision",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "AffiliateSuspended",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "AffiliateSuspensionReason",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "RefundedShopAffiliateAmount",
                table: "SellerSettlements");

            migrationBuilder.DropColumn(
                name: "ShopAffiliateAmount",
                table: "SellerSettlements");

            migrationBuilder.DropColumn(
                name: "AffiliateJoinedAt",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AffiliateRevision",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AffiliateShopRate",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AffiliateSuspended",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AffiliateSuspensionReason",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AffiliateV2Enabled",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AffiliateBaseSnapshot",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "AffiliateCapturedAt",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "AffiliateLinkIdSnapshot",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "AffiliatePlatformAmountSnapshot",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "AffiliatePlatformRateSnapshot",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "AffiliatePolicyVersion",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "AffiliateProfileIdSnapshot",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "AffiliateShopAmountSnapshot",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "AffiliateShopRateSnapshot",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "AffiliateSponsorshipIdSnapshot",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "AffiliateVisitIdSnapshot",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "TrackingSessionId",
                table: "AffiliateVisits");

            migrationBuilder.DropColumn(
                name: "QualifiedOrderId",
                table: "AffiliateReferrals");

            migrationBuilder.DropColumn(
                name: "QualifiedPeriodId",
                table: "AffiliateReferrals");

            migrationBuilder.DropColumn(
                name: "ReviewReason",
                table: "AffiliateReferrals");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "AffiliateReferrals");

            migrationBuilder.DropColumn(
                name: "PlatformCommissionAmount",
                table: "AffiliateCommissions");

            migrationBuilder.DropColumn(
                name: "PolicyVersion",
                table: "AffiliateCommissions");

            migrationBuilder.DropColumn(
                name: "ReversedPlatformAmount",
                table: "AffiliateCommissions");

            migrationBuilder.DropColumn(
                name: "ReversedShopAmount",
                table: "AffiliateCommissions");

            migrationBuilder.DropColumn(
                name: "ShopCommissionAmount",
                table: "AffiliateCommissions");

            migrationBuilder.DropColumn(
                name: "SponsorshipId",
                table: "AffiliateCommissions");

            migrationBuilder.DropColumn(
                name: "AffiliateVisitId",
                table: "AffiliateAttributions");

            migrationBuilder.DropColumn(
                name: "OrderItemId",
                table: "AffiliateAttributions");

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateCommissions_OrderItemId",
                table: "AffiliateCommissions",
                column: "OrderItemId");

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateAttributions_OrderId",
                table: "AffiliateAttributions",
                column: "OrderId",
                unique: true);
        }
    }
}
