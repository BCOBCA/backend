# Chuẩn hóa Marketplace — bàn giao kỹ thuật


> 2026-12-01: Shipping fees no longer require manual confirmation; recorded amounts become payable automatically. Bank payments remain separate. See [shipping fee handoff](remove-shipping-fee-confirmation.md).

> 2026-12-01: Manual online payment confirmation removed; verified gateway notifications remain authoritative. Shared COD/cash history retained. See [removal handoff](remove-manual-online-receipts.md).
> Quy tắc quyết toán mới nhất: cộng số dư shop sau 168 giờ từ giao thành công, khách đã thanh toán và không còn tranh chấp; không chờ GHN chuyển COD. Xem [quyết toán độc lập với tiền GHN chuyển về](settlement-independent-of-remittance.md). Các điều kiện chờ thực nhận trong nội dung cũ bên dưới đã được thay thế.

> Luồng mới nhất: GHN chuyển COD theo tài khoản hợp đồng; admin ghi nhận trực tiếp ngày, số tiền thực nhận và phân bổ, không tạo QR. Trả phí GHN riêng theo kỳ và bắt buộc ảnh chứng từ. Xem [bàn giao nhận COD và trả phí](carrier-receipts-and-fee-payments.md); nội dung QR dưới đây chỉ mô tả lịch sử.

> Cập nhật 30/11/2026: COD mới chuyển đủ về sàn; phí GHN thanh toán riêng, không cấn trừ. Admin tạo giao dịch nhận COD/QR, đính kèm chứng từ rồi xác nhận tiền vào ngân hàng; mọi thao tác có lịch sử người thực hiện. Các mô tả cấn trừ bên dưới là luồng cũ. Xem [bàn giao COD admin hiện tại](ghn-cod-admin.md).

Ngày: 28/11/2026. Phạm vi: backend, admin, seller, frontend. Yêu cầu gốc: tài liệu người dùng cung cấp, bỏ bước người mua xác nhận nhận hàng. Quyết định đã chốt: bảo vệ 168 giờ; shop phản hồi mặc định 24 giờ, cấu hình được; voucher sàn do sàn chịu và bù cho shop.

## Kết quả audit và thay đổi

| Trước thay đổi | Sau thay đổi |
|---|---|
| Giao hàng gắn với thu COD và chuyển ngay COMPLETED | Callback GHN được xác minh chuyển DELIVERED độc lập thu hộ; lưu lần giao đầu tiên của mỗi kiện từ mốc đã xác minh, lấy lần cuối giữa các kiện |
| Số dư suy từ thời gian, chưa có biên nhận tiền về | Sổ shop bất biến, biên nhận thực nhận, phiên đối soát và phân bổ cấn trừ riêng |
| Giao thành công và hoàn tất/quyết toán chưa tách | Worker hoàn tất bảo vệ độc lập với tiền về; chỉ ghi có khi đủ bảo vệ + đủ tiền về + hết tranh chấp |
| Hoàn toàn bộ, admin xử lý, thiếu tiến trình nhận hàng trả | Trả theo sản phẩm/số lượng, chỉ hoàn tiền, shop nhận/kiểm tra, bổ sung chứng cứ, chuyển admin khi từ chối/quá hạn |
| Giảm giá sàn làm giảm doanh thu shop | Chốt trợ giá sàn theo từng dòng hàng; giá trị tính tiền shop cộng lại phần sàn chịu |
| Rút tiền riêng từng settlement | Giữ số dư khi gửi yêu cầu rút; duyệt/chuyển thực tế/từ chối/thất bại; giải phóng đúng một lần |
| Thiếu đối soát phí và bồi thường | Hóa đơn phí theo người chịu; COD cấn trừ khác tiền thực chuyển; hồ sơ bồi thường chưa nhận không tính là tiền về |
| Admin finance chưa có nội dung | Trang đỏ/trắng, chín tab, báo cáo theo kỳ, số dư cuối kỳ, biểu đồ, bộ lọc, chi tiết và xuất toàn bộ kết quả lọc |

Không thay đổi lịch sử tiền đã chi. Đơn cũ có giảm giá nhưng chưa lưu nguồn tài trợ được đánh dấu FINANCE_REVIEW: admin kiểm tra chứng từ, nhập trợ giá từng sản phẩm và xác minh tỷ lệ phí gốc nếu dữ liệu cũ chưa có snapshot trước khi ghi có/hoàn tiền. Không tự đoán phân bổ hoặc tự sửa khoản đã trả.

## Vòng đời đơn và xử lý sau bán

```mermaid
flowchart LR
  P[Chờ xác nhận] --> C[Đã xác nhận] --> R[Chuẩn bị xong] --> S[Đang giao]
  S -->|GHN xác minh giao thành công| D[Đã giao]
  D --> H[Bảo vệ 168 giờ]
  H -->|Không còn tranh chấp| O[Hoàn tất đơn]
  O -->|Đủ biên nhận thực nhận và rà soát| W[Ghi có số dư shop]
  S -->|Hoàn hàng về shop| F[Chuyển hoàn]
  F --> A[Admin xử lý phí và tiền khách đã trả]
```

```mermaid
flowchart LR
  Q[Khách chọn hàng và số lượng] --> T[Shop phản hồi trong 24 giờ]
  T -->|Chấp nhận trả hàng| V[Khách đăng ký vận đơn trả]
  V --> I[Shop nhận và kiểm tra]
  I --> G[Đủ điều kiện hoàn tiền]
  T -->|Chỉ hoàn tiền| G
  T -->|Từ chối hoặc quá hạn| A[Admin và khiếu nại]
  I -->|Tranh chấp| A
  A --> E[Bổ sung minh chứng / kết luận có lý do]
  E --> G
  G --> B[Admin đối chiếu chứng từ hoàn thực tế]
  B --> L[Hoàn tiền và điều chỉnh sổ]
```

Tạo yêu cầu mới đóng đúng thời điểm DeliveredAt + 168 giờ; xử lý yêu cầu đã gửi vẫn tiếp tục sau hạn. Nhận lại hàng không tự hoàn tiền. Ngoại lệ sau hạn cần admin xác minh; doanh thu đã ghi có bị giữ tương ứng đến khi kết luận.

## Dòng tiền và công thức

```mermaid
flowchart LR
  U[Khách] -->|Online đã xác minh| P[Sàn thực nhận]
  U -->|COD| G[GHN giữ hộ]
  G -->|Chứng từ đối soát khớp| P
  G -->|Cấn trừ hóa đơn phí hợp lệ| F[Phí được thanh toán bằng cấn trừ]
  P --> H[Chờ bảo vệ / tranh chấp / rà soát]
  H --> S[Số dư shop sau phí và công nợ]
  S --> R[Giữ tiền yêu cầu rút]
  R -->|Chuyển khoản thực tế| B[Ngân hàng shop]
  R -->|Từ chối / thất bại| S
```

- Giá trị hàng shop = tiền khách trả cho hàng + trợ giá voucher sàn. Voucher shop chịu vẫn giảm giá trị hàng shop.
- Phí sàn = làm tròn(giá trị hàng shop × tỷ lệ đã chốt khi đặt hàng, 2 chữ số). Không lấy tỷ lệ/giá sản phẩm hiện tại để tính lại đơn cũ.
- Tiền shop = giá trị hàng shop − phí sàn − phần doanh thu đã hoàn − phí shop chịu − công nợ được cấn trừ; khoản đang giữ cho tranh chấp/rút tiền chưa khả dụng.
- Hoàn từng số lượng lấy từ tổng tiền khách trả gốc theo tỷ lệ số lượng, làm tròn cộng dồn để không mất đồng cuối. Hoàn khách không cộng phần sàn tài trợ; trợ giá và phí/net shop được đảo theo cùng phần hàng.
- COD đối soát = tiền ngân hàng thực chuyển + phí đã cấn trừ. Phí vượt COD còn là khoản phải trả, không ghi tiền thực chuyển âm và không chi lại phí đã cấn trừ.
- Phí CARRIER tự chịu không được đưa vào khoản sàn phải trả, không cấn COD và không chi bằng tiền sàn.
- Bồi thường yêu cầu/được duyệt/thực nhận tách riêng; không thay thế biên nhận COD, không tự ghi có shop, không tự xác nhận hoàn khách.
- Báo cáo tách phát sinh trong kỳ với số dư cuối kỳ theo múi giờ Việt Nam. Tổng lấy từ toàn bộ tập dữ liệu, không lấy từ trang danh sách đang mở. CSV giới hạn rõ 50.000 dòng, có chống công thức bảng tính.

## Schema, migration và đồng thời

Bảng mới: MarketplaceFinanceConfigurations, PlatformReceipts, CarrierReconciliations, ShippingCharges, CarrierChargeAllocations, ShopLedgerEntries, ShopWithdrawals, OrderComplaints, RefundLines, AfterSalesEvents, SettlementRefundAllocations, CarrierCompensations.

Mở rộng Order (DeliveredAt, ProtectionExpiresAt, SettledAt, fee snapshot, FinanceReviewRequired), Shipment (COD thu được), SellerOrder/OrderItem/Settlement (trợ giá sàn), Refund (phương án, các bước trả, hạn shop, chứng cứ, vận đơn, phân bổ đảo tiền), AffiliateCommission (phần đã đảo).

Migration bổ sung, chưa áp dụng vào CSDL ứng dụng:

1. 20261128085122_MarketplaceFinanceProtection
2. 20261128091150_MarketplaceFinanceAuditTrail — backfill ngày giao từ dữ liệu cũ và mốc đóng refund.
3. 20261128094748_PlatformVoucherFunding
4. 20261128101809_CarrierCompensationEvidence
5. 20261128142447_LegacyVoucherFundingReview — giữ các đơn cũ giảm giá chưa chi để rà soát trợ giá.

Kiểm chứng migration trên PostgreSQL tạm, có kiểm tra dữ liệu đã tồn tại. Không chạy Down trên CSDL dùng chung. Trước triển khai cần sao lưu, xem SQL Up và thử trên bản sao dữ liệu thực.

Tiền dùng decimal(18,2), tỷ lệ snapshot(18,6). Giao dịch SERIALIZABLE, xmin, khóa điều phối theo shop, unique reference/idempotency và sự kiện bất biến chống ghi trùng. Xung đột trả 409 để thử lại toàn bộ yêu cầu với cùng khóa. Ngân hàng shop mã hóa, danh sách chỉ hiện số che; đọc bản rõ có audit. Không ghi thông tin ngân hàng vào log.

## API và giao diện

- Admin: `/api/admin/marketplace-finance/overview`, `/records/{section}`, `/shops/{id}`, `/report/{section}`, `/export/{section}`, `/configuration`; carrier-reconciliations và chi tiết phân bổ, shipping-charges/payment, carrier-claims/status, withdrawals/status/bank-details, returns/decision/messages, complaints/decision, exception-refund, funding-review.
- Seller: `/api/seller/stores/{storeId}/wallet`, `/returns`, `/finance-settings`, `/withdrawals`, `/returns/{id}` và decision/inspection/messages.
- Buyer: `/api/orders/{id}/return-window`, `/refunds` (khóa Idempotency-Key), `/returns`, `/returnable-items`, `/complaints`; `/api/returns/{id}` và shipment/messages; chi tiết khiếu nại.
- Admin có chín tab: tổng quan, giao dịch, quyết toán, đối soát vận chuyển, số dư shop, yêu cầu rút, hoàn tiền/khiếu nại, công nợ, cấu hình. Cấn trừ, phí và bồi thường là nhóm riêng trong vận chuyển. Nhấn cả dòng mở chi tiết trong trang.
- Seller: Cài đặt → Ví của shop → Rút tiền/lịch sử; danh sách yêu cầu trả mở tiến trình nhận/kiểm tra.
- Buyer: Đã giao hiển thị riêng Hoàn tất; tạo yêu cầu theo số lượng gốc còn lại, ảnh phóng trong web, đăng ký gửi trả và bổ sung minh chứng.

## Tệp chính

Backend: `Common/MarketplaceLedger.cs`, `MarketplaceMoneyRules.cs`, `StoreVoucherPricing.cs`, `SellerWalletRules.cs`; `Services/MarketplaceLedgerService*.cs`, `AdminFinanceService*.cs`, `AfterSalesService.cs`, `RefundSettlementService*.cs`, `FinanceService.cs`, `OrderService.cs`, `GhnFulfillmentService.cs`, `SellerWalletService.cs`; DTO, entity/config/migration tương ứng; năm controller tài chính/sau bán và MarketplaceProtectionWorker; MarketplaceFinanceFlowTests*.cs cùng các regression fixture cũ.

Admin: `src/screens/FinanceScreen.tsx`, `src/components/finance/*`, `src/features/finance.ts`, `useFinance.ts`, `services/client.ts`, `app/finance.tsx`, `app/complaints.tsx`, finance/session tests. Giữ nguyên các thay đổi sản phẩm, hỗ trợ và voucher đang có.

Seller: WalletScreen, ShopWithdrawalsScreen, ReturnRequestsScreen, ReturnRequestDetailScreen, features wallet/after-sales/model/dashboard/order-detail/order-print, mapper/client và các route liên quan.

Frontend: BuyerAfterSales, BuyerReturnAction, OrderDetailView/OrderListCard, services after-sales/order-detail/order-returns, route refund/order/member và các test liên quan.

## Kiểm chứng và giới hạn vận hành

Kết quả cuối: backend 395/395, admin 52/52, seller 301/301, frontend 564/564. TypeScript của ba app, lint admin/seller và lint các phần buyer thay đổi đều qua; cả ba app export web thành công. Chrome dùng API fixtures tách biệt để xác minh giao diện ở 320/768/1024/1440 px, không ghi dữ liệu giả vào hệ thống. Backend dùng PostgreSQL scratch và HTTP handler GHN giả có kiểm tra dữ liệu gửi/nhận để xác minh logic callback thật trong code.

Chưa xác nhận hoạt động production: cổng thanh toán online chưa tích hợp; GHN đang dùng cấu hình staging; chuyển/hoàn tiền và biên nhận ngân hàng hiện admin đối chiếu chứng từ, chưa có bank API/webhook để xác minh tự động. Video nhận bằng liên kết, chưa có trình phát/video upload riêng. Đơn nhiều shop được tách độc lập; trường hợp lịch sử một đơn nhiều kiện có kết quả giao/hoàn trộn cần admin phân bổ thực tế vì schema cũ chưa có ShipmentItems. Không dùng callback giao hàng để suy rằng sàn đã nhận tiền. Mốc bảo vệ lấy updated_date từ API GHN đã xác thực; thiếu dữ liệu thì bắt đầu bảo vệ lúc hệ thống tiếp nhận, không cho Time do bên gọi tự gửi làm hết hạn sớm. Vì updated_date là lần cập nhật cuối, callback đến muộn có thể kéo dài bảo vệ; cần kiểm chứng log giao hàng/proof-of-delivery thực tế ở GHN production để chốt mốc giao chính xác hơn.

Luồng hỗ trợ chung tách khỏi khiếu nại tài chính. Điều kiện pháp lý về phí khách đổi ý, trách nhiệm lỗi và thông tin tài khoản nhận hoàn COD cần chốt trong chính sách vận hành; không mặc định GHN hoàn tiền trực tiếp cho khách.

Nguồn đối chiếu GHN: https://developer.ghn.vn/en/docs/order/info và https://developer.ghn.vn/en/docs/webhook/callback-order-status. Phân biệt is_cod_collected với is_cod_transferred; không giả lập endpoint chuyển tiền GHN.

## Ma trận đối chiếu 35 tình huống

Mã test dưới đây nằm trong `backend/BCOBCA.Tests`. Các fixture GHN kiểm tra HTTP/data của client thật trong code; không đại diện giao vận hoặc chuyển khoản thật.

| # | Tình huống | Bằng chứng |
|---|---|---|
| 1 | Online giao thành công, hết 7 ngày | ActualReceiptAndProtectionAreIndependentCreditGates ONLINE |
| 2 | COD đã giao, tiền chưa về | ProtectionCompletionDoesNotInventCarrierCashOrReleaseUnreceivedShopMoney |
| 3 | Tiền COD về trước hạn | ActualReceiptAndProtectionAreIndependentCreditGates COD 3 ngày |
| 4 | COD đủ tiền và hết bảo vệ | Cùng test COD 8 ngày; CodRequiresCompleteRemittanceThenCreditsOnceAndWithdrawalReservesRealBalance |
| 5 | Khách xác nhận trước hạn | Không áp dụng: theo chỉ dẫn người dùng, không có bước/nút này; VerifiedCarrierDelivery xác minh độc lập |
| 6 | Gửi vào ngày cuối | PartialReturnsUseOriginalMoneyAndHoldUntilActualRefundEvenPastDaySeven ở ngày thứ 7; SellerWalletTests kiểm tra đúng biên 168 giờ |
| 7 | Yêu cầu kéo dài quá hạn | PartialReturnsUseOriginalMoneyAndHoldUntilActualRefundEvenPastDaySeven |
| 8 | Shop chấp nhận | Cùng test: nhận, gửi trả, kiểm tra, duyệt và hoàn |
| 9 | Shop từ chối, khách khiếu nại | ShopTimeoutAndComplaintNeverReleaseDisputedFunds(shopRejects=true) |
| 10 | Shop quá 24 giờ | Cùng test(shopRejects=false), worker chuyển ESCALATED |
| 11 | Trả toàn bộ | CompletedRefundDoesNotEraseCarrierReceivableOrBlockLaterRemittance |
| 12 | Trả một phần đơn | PartialReturnsUseOriginalMoneyAndHoldUntilActualRefundEvenPastDaySeven |
| 13 | Chỉ hoàn, không gửi trả | CompletedRefundDoesNotEraseCarrierReceivableOrBlockLaterRemittance; PlatformFundsVoucherAndPartialReturnsReverseOnlyCustomerCashAndOriginalSubsidy |
| 14 | Một phần số lượng cùng SKU | PartialReturnsUseOriginalMoneyAndHoldUntilActualRefundEvenPastDaySeven, số lượng 1/3 và số lẻ cộng dồn |
| 15 | Đã nhận hàng trả, chưa hoàn tiền | Cùng test: tiền vẫn giữ, không tự xác nhận hoàn |
| 16 | Giao COD thất bại | OnlineShipmentNeverCollectsMerchandiseAgainAndFailedCodReturnReleasesHeldInventory |
| 17 | Khách từ chối nhận | Cùng nhánh chuyển hoàn COD, chưa ghi thu; GhnLifecycleRulesTests cho trạng thái giao thất bại/chuyển hoàn |
| 18 | Phí phát sinh khi hoàn | RecordCharge/fee-netting và CodRequiresCompleteRemittance... kiểm tra phí riêng và nghĩa vụ shop |
| 19 | Shop thiếu tiền trả phí | CodRequiresCompleteRemittance...: khả dụng 5.000, phí 20.000, nợ 15.000 |
| 20 | Doanh thu mới cấn nợ | Cùng test: ghi DEBT_OFFSET đúng 15.000, không trừ hai lần |
| 21 | Phí đơn online cấn phiên COD | OnlineShippingInvoiceCanOffsetOtherCodWithoutCollectingOnlineMerchandiseAgain |
| 22 | Phiên COD chênh lệch | CarrierDifferenceDoesNotPostAndFeesExceedingCodLeaveOnlyRealUnpaidRemainder: lưu EXCEPTION, không ghi receipt/offset |
| 23 | Phí lớn hơn COD | Cùng test: phí 120.000, COD 100.000, thực chuyển 0, còn phải trả 20.000 |
| 24 | Điều chỉnh sau quyết toán | AdminExceptionHoldsAlreadyCreditedFundsAndReleasesOnceOnRejection; FinanceFlowTests giữ kiểm tra đảo khoản chi cũ và thu hồi |
| 25 | Webhook thanh toán lặp | Chưa có gateway online/webhook thực. Manual receipt có unique reference; không tuyên bố đã kiểm thử webhook của một cổng chưa tích hợp |
| 26 | Webhook vận chuyển sai thứ tự/lặp | VerifiedCarrierDeliveryStartsProtectionWithoutBuyerConfirmationOrCollectionDependency; SellerReadTests |
| 27 | Worker chạy đồng thời | ConcurrentWorkersAndWithdrawalRequestsCannotDoubleCreditOrOverspend |
| 28 | Hoàn thất bại và thử lại | PartialReturns... từ chối khi thiếu chứng từ, giữ APPROVED, thử lại và replay không nhân đôi tiền/tồn; lỗi gateway hoàn tiền thật còn phụ thuộc tích hợp |
| 29 | Shop gửi rút đồng thời | ConcurrentWorkersAndWithdrawalRequestsCannotDoubleCreditOrOverspend: chỉ một khoản giữ được tạo |
| 30 | Từ chối/chuyển khoản thất bại | Cùng test, outcome REJECTED và FAILED, WITHDRAW_RELEASE đúng một lần |
| 31 | Đơn nhiều shop | StoreSplitCheckoutFlowTests và StoreOwnedProductsFlowTests: độc lập đơn, voucher, hủy, phạm vi dữ liệu |
| 32 | Voucher và hoàn một phần | PlatformFundsVoucherAndPartialReturnsReverseOnlyCustomerCashAndOriginalSubsidy, cả tiền khách 80.000 và 0; LegacyDiscountFundingMustBeReviewedAndPendingReturnKeepsTheVerifiedSubsidy |
| 33 | Nhiều kiện giao khác lúc | MultipleShipmentsUseLastActualDeliveryAndAccumulateOnlyVerifiedCod |
| 34 | COD chuyển một phần | CodRequiresCompleteRemittance...: chưa đủ tiền không ghi có |
| 35 | Báo cáo theo kỳ | ReportsUseAllRowsBeforePagingAndHistoricalBalancesExcludeLaterEntries; test tổng hợp phí/cash/offset, compensation và CSV |

Bổ sung: phí CARRIER tự chịu bị chặn khỏi offset/payout; bồi thường chỉ ghi tiền sau PAID có chứng từ; trợ giá cũ được rà soát trước khi chi; callback Time giả cũ không rút ngắn bảo vệ; zero-credit order không làm kẹt worker; số dư không lộ qua shop khác.

## Kết quả kiểm chứng cuối — 28/11/2026

- Backend: **395 ca qua, 0 lỗi**, toàn bộ BCOBCA.Tests với .NET 10 và PostgreSQL 18 tạm tại loopback port 55433. Có migration lên schema mới và migration dữ liệu cũ trong scratch DB; không dùng CSDL ứng dụng.
- Admin: **52 ca qua**, typecheck/lint/export web qua. Chrome: 320/768/1024/1440, chín tab, chi tiết shop, rà soát trợ giá cũ, hộp đối soát. Bộ lọc ngày/nút xuất nằm trọn trong màn hình 320; không tràn ngang hoặc lỗi JS.
- Seller: **301 ca qua**, typecheck/lint/export web qua. Chrome: Cài đặt → Ví, bộ lọc số dư, yêu cầu trả, lỗi/tải lại không giữ số tiền cũ; gửi form rút tiền có Idempotency-Key và đúng cấu hình hạn mức.
- Buyer: **564 ca qua**, typecheck/lint phần thay đổi/export web qua. Chrome: gửi yêu cầu trả theo số lượng, chặn tạo mới sau hạn, vẫn gửi khiếu nại trong bảo vệ khi trạng thái COD chưa cập nhật; không có bước xác nhận nhận hàng.
- Rà soát độc lập qua Codex CLI đọc code và agent review. Các phát hiện về zero-cash partial, legacy voucher funding, zero-credit starvation, late online/COD receipt, phí carrier chịu và khoản bồi thường duyệt thấp hơn yêu cầu đều đã xử lý/kiểm thử. Không sửa cấu hình production hoặc thực hiện giao dịch ngân hàng.
- Chưa commit/push. Chưa áp dụng năm migration vào CSDL ứng dụng. Các bước kết nối gateway, GHN production và xác thực ngân hàng tự động vẫn là công việc triển khai bên ngoài được mô tả ở trên.
