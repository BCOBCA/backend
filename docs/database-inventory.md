# Database inventory

43 core tables extracted from supplied Word; 14 designed extensions. Additions and nullable lifecycle timestamps are recorded in schema JSON and spec.

| Table | Fields | Source |
|---|---:|---|
| Accounts | 12 | Word |
| Users | 13 | Word |
| UserAddresses | 11 | Word |
| RefreshTokens | 9 | Word |
| Brands | 16 | Word |
| BrandMembers | 6 | Word |
| BrandCategories | 6 | Word |
| Categories | 7 | Word; IconUrl removed by migration |
| Products | 16 | Word |
| ProductImages | 5 | Word |
| ProductVariants | 10 | Word |
| ProductFavorites | 4 | Word |
| ProductReviews | 8 | Word |
| Carts | 4 | Word |
| CartItems | 7 | Word |
| Orders | 19 | Word |
| OrderItems | 11 | Word |
| OrderStatusHistories | 7 | Word |
| Shipments | 7 | Word |
| Payments | 9 | Word |
| PaymentTransactions | 9 | Word |
| Refunds | 8 | Word |
| MembershipTiers | 7 | Word |
| UserMemberships | 9 | Word |
| PointTransactions | 9 | Word |
| DailyCheckIns | 6 | Word |
| Vouchers | 13 | Word |
| UserVouchers | 6 | Word |
| VoucherUsages | 7 | Word |
| VoucherTargets | 5 | Word |
| AffiliateProfiles | 6 | Word |
| AffiliateReferrals | 7 | Word |
| AffiliateCommissions | 9 | Word |
| AffiliateWallets | 6 | Word |
| AffiliateWalletTransactions | 8 | Word |
| AffiliateWithdrawals | 10 | Word |
| Services | 11 | Word |
| ServiceRequests | 9 | Word |
| ServiceQuotations | 8 | Word |
| Banners | 9 | Word |
| Articles | 9 | Word |
| Notifications | 9 | Word |
| Feedbacks | 9 | Word |
| BrandCategoryMappings | 3 | Designed extension |
| SellerOrders | 8 | Designed extension |
| SellerSettlements | 9 | Designed extension |
| InventoryMovements | 6 | Designed extension |
| InventoryReservations | 7 | Designed extension |
| AffiliateLinks | 5 | Designed extension |
| AffiliateAttributions | 5 | Designed extension |
| DeviceTokens | 5 | Designed extension |
| AuditLogs | 6 | Designed extension |
| CheckInRules | 4 | Designed extension |
| PointExpirations | 6 | Designed extension |
| OrderVoucherApplications | 4 | Designed extension |
| ProductReviewImages | 4 | Designed extension |

## Bổ sung sau schema nguồn

Inventory phía trên mô tả 57 bảng ban đầu; lần mở rộng đầu tiên tăng lên 60 bảng với `AccountActionTokens`, `SellerSettlementAdjustments`, `SellerSettlementRecoveries`. Đây là danh sách lịch sử, không phải toàn bộ schema hiện tại. Migrations và EF configurations là nguồn chính xác cho schema.

## Loại bỏ bảng không dùng — 2026-12-07

Model hiện tại còn 103 bảng, chưa tính EF history. Migration `RemoveUnusedBrandCategoriesAndPointExpirations` xóa `BrandCategoryMappings`, `BrandCategories` và `PointExpirations`; các dòng tương ứng ở danh sách nguồn phía trên chỉ còn ý nghĩa lịch sử. `Categories`, `Brands`, `UserMemberships`, `PointTransactions` và các bảng ví vẫn được giữ. Rollback chỉ tái tạo cấu trúc ba bảng, không phục hồi dữ liệu đã xóa.
