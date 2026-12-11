# Báo cáo tài chính Admin — 11/12/2026

## Phạm vi và quyết định

Yêu cầu mới trong `docs/specs/admin-finance-reporting-2026-12-11.md` thay thế
yêu cầu trước đó về lọc mọi khoản tiền theo đơn giao thành công. Online được
ghi nhận khi trả tiền; phí sàn theo quyết toán. Chỉ sửa báo cáo Admin.

Không thay đổi mã nghiệp vụ tạo/đặt đơn, thanh toán/COD/webhook, giao hàng/GHN,
hủy/trả/hoàn tiền, voucher, phí sàn, Affiliate, ví Buyer/Seller, quyết toán 7 ngày,
rút tiền hoặc background jobs. Không có migration hay cập nhật dữ liệu cũ.
Xuất file giữ audit FINANCE_EXPORT có sẵn; không tạo giao dịch tài chính.

## Nguồn và công thức

| Chỉ tiêu | Nguồn thực tế / cách ghi nhận |
|---|---|
| Khách thanh toán | Payment có PaidAt, PAID/PARTIALLY_REFUNDED/REFUNDED; COD từ bằng chứng thu hộ, không từ thao tác đặt đơn |
| Online | Các giao dịch không phải COD; bao gồm WALLET, tách walletPaid để tra cứu. Ví không được tính thành tiền ngân hàng |
| COD | CarrierCodCollection; fallback shipment + sự kiện delivered hợp lệ khi chưa có collection riêng; giữ ngày/số tiền thu gốc |
| Hoàn khách | Refund COMPLETED, ngày CompletedAt, Amount − ShippingDeductionAmount; không dùng ngày tạo đơn |
| Sau hoàn tiền | customerPaid − refundPaid; được phép âm khi hoàn đơn của kỳ trước |
| Phí sàn đã quyết toán | SellerSettlement.FeeAmount theo SettledAt, legacy PAID theo PaidAt; trừ SettlementRefundAllocation.FeeAmount theo ngày điều chỉnh, không sớm hơn quyết toán |
| Voucher sàn | PlatformVoucherSubsidy và phân bổ hoàn nhập, theo ngày ghi nhận hợp lệ hiện có; voucher shop không vào chi phí sàn |
| Vận chuyển sàn chịu | ShippingChargeRules.Movements.PlatformCost theo ngày nghĩa vụ/điều chỉnh; phí hoàn hàng là phần nằm trong tổng này |
| Affiliate sàn chịu | AffiliateBudgetEntry SETTLE/REVERSAL; legacy từ giao dịch hoa hồng đã ghi nhận theo chính sách gốc |
| Chênh lệch phí–chi phí | Phí sàn sau điều chỉnh − voucher − vận chuyển − Affiliate đã ghi nhận; không gọi lợi nhuận ròng |
| Quyết toán vào ví shop | ShopLedgerEntry SETTLEMENT_CREDIT trong kỳ; không suy từ việc đã qua 7 ngày |
| Chuyển khoản shop | CashRecords từ withdrawal PAID/CompletedAt/ActualCashAmount và giao dịch legacy đã xác nhận |
| Chờ quyết toán shop | Quyền lợi chưa quyết toán đến cutoff, sau phân bổ hoàn tiền; có preview từ snapshot gốc khi hệ thống chưa tạo SellerSettlement, không ghi sổ |
| Tiền yêu cầu rút | Yêu cầu chưa kết thúc tại cutoff; quyết định từ chối có ReviewedAt không xóa số giữ của kỳ trước |
| COD phải thu GHN | Số dư đầu kỳ + collection trong kỳ − COD đã nhận/đối chiếu, theo các giao dịch có ngày; gồm số chuyển tiếp |
| Phí phải trả GHN | Nghĩa vụ phí thực tế trừ thanh toán/cấn trừ hiện có, tách phí GHN cần hoàn; gồm đầu kỳ |
| Chờ hoàn | Refund chưa đóng/chưa hoàn tại cutoff; CompletedAt được dùng khi dữ liệu cũ thiếu ClosedAt |
| Tranh chấp | Phần quyền lợi đang bị chặn quyết toán và RETURN_HOLD/RETURN_RELEASE thực tế; không cộng thêm vào tổng nghĩa vụ vốn đã bao gồm khoản này |
| Dòng tiền | PlatformReceipt, khoản chi/rút/hoàn/thu hồi đã xác nhận trong CashRecords; không tính cộng ví nội bộ hay voucher thành tiền mặt |

Thanh toán và chi phí cũ không bị xóa khi trạng thái đơn đổi sang hủy/hoàn.
Không tính lại phí theo cấu hình hiện tại. Các phép tổng hợp dùng decimal tại DB.
Chi tiết thanh toán được bổ sung khách hàng, cửa hàng, số hoàn của đơn tại cutoff,
phương thức và mã giao dịch bằng truy vấn theo lô, không N+1.

## API và contract Admin

Giữ route hiện có dưới `/api/admin/marketplace-finance`:

- `GET insights`: phí sàn dùng basis đã quyết toán; online không chờ giao hàng.
- `GET overview`: giữ khả năng kiểm tra accrual hiện có; query
  `settledFeesOnly=true` chọn phí theo quyết toán cho các báo cáo liên quan.
- `GET records/{section}` và `reports/{section}/workbook`: thêm nhóm đọc
  `COMPLETED_REFUNDS`, `SHOP_HISTORY`; các nhóm khác được tái sử dụng.
- `GET shops/portfolio`: thêm `settledInPeriod`, `paidInPeriod`.
- `GET shops/{id}/history`: tái sử dụng lịch sử sổ shop.
- `GET reports/SUMMARY/workbook`: 7 sheet từ cùng transaction/cutoff,
  metadata kỳ, thời điểm, VND, tổng, chi tiết và giới hạn dữ liệu.

FinancePeriod thêm optional `settledFeesOnly=false`, `asOf=null`. `asOf` phải nằm
trong kỳ và không vượt hiện tại. UI truyền cutoff của lần tải vào chi tiết và
export. Range chặn dữ liệu tương lai. Không đổi API Buyer/Seller.
Các bảng phân trang tại server; export tối đa 50.000 dòng, bỏ giới hạn trang.
Tìm kiếm theo mã, tham chiếu, khách và shop. Mọi API yêu cầu Admin/SuperAdmin.

## UI

- Header: UTC+7, cập nhật, export; hôm nay/hôm qua, 7/30 ngày, tháng/quý/năm hiện
  tại và liền trước, tùy chỉnh. Kỳ hiện tại hiển thị rõ ngày thực tế đã có số liệu.
- Thẻ thanh toán đủ online/COD, hoàn khách, sau hoàn; không badge “Mới”.
- Phí sàn đã quyết toán, chi phí và chênh lệch; phí cổng/khác hiện “Chưa có dữ liệu”.
- GHN: phát sinh, tiền nhận/trả, đầu kỳ/cuối kỳ; mở đúng khoảng ngày đã chọn.
- Shop: tiền cộng ví, tiền chuyển khoản trong kỳ; chờ quyết toán/yêu cầu rút tại cutoff.
- Hoàn tiền/công nợ; dòng tiền thực tế; hai biểu đồ thanh toán và phí/chi phí.
- Chi tiết đọc có tìm kiếm/bộ lọc/phân trang/export; danh sách shop có avatar,
  khoản tiền theo kỳ, đơn chờ quyết toán và lịch sử. Không thêm thao tác chi tiền.
- Skeleton, empty/error/retry; card gọn, responsive; mobile không cắt nút export.

## Giới hạn có công bố

- Không đủ feed quyết toán cổng và số dư ngân hàng đầu kỳ: không suy số dư ngân hàng.
- Chưa có sổ phí cổng và chi phí vận hành khác: không mặc định 0, không gọi lợi nhuận ròng.
- Bản ghi legacy thiếu ngày duyệt/đóng hoặc phân bổ không đủ để tái dựng toàn bộ
  trạng thái quá khứ. UI/file có ghi chú; không sửa nghiệp vụ để tạo dữ liệu bù.
- Preview chưa quyết toán dùng giá trị và snapshot mà hệ thống đang cung cấp;
  đơn thiếu mức phí gốc vào danh sách rà soát, không áp phí hiện tại.
- Kiểm chứng dữ liệu bằng DB thử nghiệm local; chưa đối chiếu hoặc deploy production.

## File chính

Backend: `AdminFinanceService.cs`, `.Events.cs`, `.Insights.cs`, `.Records.cs`,
`.Settlements.cs`, `.Reports.cs`, mới `.PaymentDetails.cs`, `.Workbook.cs`;
`DTOs/MarketplaceFinanceDtos.cs`, `DTOs/FinanceWorkspaceDtos.cs`,
`Common/FinanceWorkbook.cs`; tests `MarketplaceFinanceFlowTests.AdminReporting.cs`,
và cập nhật kỳ phí trong `.Workspace.cs` theo yêu cầu mới.

Admin: `FinanceOverviewScreen`, `FinanceRecordDialog`, `FinanceOverviewUI`, mới
`FinanceResultChart`, `FinanceStoreDetails`, `services/finance-export.ts`;
`features/finance-overview.ts`, `features/dashboard.ts`, `features/complaints.ts`,
`DateRangePicker`, truyền bộ lọc vào `CarrierReconciliationScreen`; tests tương ứng.
Các thay đổi sidebar, GHN và system-error có sẵn từ công việc trước được giữ lại.

## Kiểm chứng

- 52 integration cases backend đã đạt: thanh toán trước giao, COD có/không bằng
  chứng, hoàn nhiều kỳ, voucher, điều chỉnh, quyết toán, công nợ đầu kỳ, quyền và XLSX.
- Sau bản sửa refund CompletedAt không ClosedAt: 19 cases liên quan đã đạt;
  kiểm thử an toàn Excel thêm 1 case đạt. Các lượt này có trùng với bộ 52 cases.
- 135 tests Admin, typecheck, lint và web build cuối cùng đạt. API build 0 warning,
  0 error. `git diff --check` đạt ở cả hai repo.
- Chrome thực: desktop và mobile 375px; query cutoff/basis, thông tin người trả,
  shop/đơn chờ/lịch sử; không NaN hoặc lỗi console. Dữ liệu mock chỉ ở `.tools`.
- PostgreSQL chỉ 127.0.0.1:55433; mọi lệnh test ép connection local, PayOS/GHN tắt.
- Chưa push hoặc deploy.
