# Kế hoạch đề xuất sửa đặt hàng, giao hàng và tiền online

Trạng thái: được người dùng duyệt triển khai ngày 12/12/2026. Dựa trên năm ca trong `review.md` và `results.json` tại commit backend `010c01a`.

## Nguyên tắc

- Tách tiền ngân hàng đã nhận, tiền phân bổ thanh toán đơn, tiền phải hoàn khách và doanh thu sàn. Một khoản chuyển ngân hàng chỉ ghi thực thu một lần.
- Thiếu tiền không thành PAID và không được giao hàng. Tiền đang giữ để hoàn cũng không được tái sử dụng để thanh toán đơn.
- Tách trạng thái vật lý vận đơn khỏi quyết định tranh chấp/tài chính; không giả lập DELIVERED để mở khóa hoàn.
- Mọi ghi nhận, phân bổ và chi hoàn có khóa transaction, cap tổng, tham chiếu chống trùng và lịch sử. HTTP provider diễn ra ngoài transaction DB dài.
- Giữ chính sách bảo vệ bảy ngày cho luồng sau giao; nhánh sự cố trước giao phải có điều kiện riêng. Không tự phạt buyer/shop hoặc chờ carrier bồi thường mới lập nghĩa vụ hoàn khách.

## Schema dự kiến cần duyệt trước khi làm

Một bảng mới, không sửa migration đã commit:

| Đối tượng | Đề xuất | Lý do |
|---|---|---|
| OnlineBankReceipts | Bảng biên nhận từng giao dịch ngân hàng đã xác minh: provider, bank reference, checkout/payment gốc, user, amount, thời gian ngân hàng, thời gian ghi sổ, bằng chứng; unique(provider, bank reference) | Giữ được cả thanh toán thiếu/thừa trước khi đơn đủ điều kiện PAID, có nguồn tiền độc lập với đơn và chống webhook/refresh ghi trùng |
| PlatformReceipts.OnlineBankReceiptId | Thêm FK nullable | Liên kết các phân bổ theo đơn con về cùng giao dịch thật; tổng phân bổ không vượt nguồn, hỗ trợ đối soát nhóm nhiều shop |
| Refunds.OnlineBankReceiptId | Thêm FK nullable | Truy nguyên và giới hạn hoàn phần tiền chưa phân bổ/tiền thừa theo biên nhận thật |
| PlatformReceipts.ActorAccountId | Cho phép null cho ghi nhận ONLINE tự động có nguồn xác minh | Phân biệt hệ thống ghi tự động với admin thao tác; không giả mạo người xác nhận |
| Shipments.NextStatusCheckAt | Thêm timestamp nullable + index lịch kiểm tra | Poll trạng thái giao đi độc lập lịch tạo vận đơn và lịch phí |
| Shipments.LastStatusCheckedAt | Thêm timestamp nullable | Theo dõi lần kiểm tra thành công gần nhất và cảnh báo quá hạn |

Schema này được duyệt cùng kế hoạch triển khai. Các trạng thái nghiệp vụ mới sử dụng cột string hiện có, không mặc nhiên cần thêm cột enum. Chi tiết constraint/độ dài và quy tắc backfill phải nằm trong đặc tả trước migration; không tự cập nhật DB chính.

## Task 1 — Lưu biên nhận online và sửa báo cáo thực thu

Description: một giao dịch ngân hàng PayOS được xác minh sinh một OnlineBankReceipt; webhook, refresh và retry cùng về một bước ghi nhận. Tách giao dịch thực khỏi các PaymentTransaction logic của đơn con.

Acceptance:
- Một biên nhận 100.000đ chia hai shop không bị tính thành 200.000đ hoặc thêm 100.000đ khi webhook lặp.
- CashRecords lấy biên nhận online làm nguồn thực thu chuẩn; không cộng lại PlatformReceipt có liên kết cùng nguồn. COD và dữ liệu lịch sử giữ cách ghi nhận phù hợp.
- Tiền chưa phân bổ vẫn hiện trong đối soát/nghĩa vụ giữ tiền; không trở thành doanh thu, thu nhập hay khả dụng ví sàn.
- Ngày ngân hàng và ngày ghi sổ tách biệt; dữ liệu tới sau kỳ khóa được xử lý bằng điều chỉnh ở kỳ mở, giữ chứng cứ gốc.

Files: PayOsCheckoutService.Capture.cs, OnlinePaymentService.cs, AdminFinanceService.Cash.cs, entity/config/migration và tests. Phụ thuộc: schema được duyệt. Chia thành phần persistence/ingestion, cash-report mapping và kiểm thử nhiều shop để mỗi bước review được.

## Task 2 — Hoàn/đối soát tiền QR thiếu hoặc thừa

Description: đọc số tiền từ biên nhận đã lưu. Còn hạn và thiếu thì giữ PENDING, cho xem số thiếu; hết hạn/hủy thì tạo hồ sơ tiền chưa phân bổ để xử lý. Đủ tiền hợp lệ mới phân bổ và đặt đơn; tiền thừa là nghĩa vụ riêng.

Acceptance:
- Đơn 100.000đ nhận 30.000đ: mở lại vẫn thấy 30.000đ. Hết hạn hủy đơn/giải phóng giữ hàng theo quy tắc, đồng thời có hồ sơ chờ hoàn/đối soát 30.000đ.
- Admin xác nhận hoàn vào ví đúng một lần; không tự hoàn về ngân hàng hoặc gán payment PAID/REFUNDED toàn bộ khi thực tế chỉ nhận một phần.
- Nhánh hoàn tiền chưa phân bổ không đảo kho, điểm, affiliate hay doanh thu shop vì đơn chưa được thực hiện. Không dùng nhánh hoàn hàng thông thường để lách ràng buộc này.
- Tổng đã phân bổ + khoản đang dành để hoàn + đã hoàn không vượt tiền thật nhận; cùng giao dịch không dùng lại sau khi đã hoàn một phần, kể cả PayOS sau đó báo tổng amountPaid đủ.
- Các trường hợp vượt tổng, giao dịch trùng, callback muộn và dữ liệu cũ không rõ nguồn phải vào đối soát; không tự tạo thêm tiền cho lịch sử.

Files: PayOsCheckoutService, RefundSettlementService nhánh nguồn tiền riêng, UserWalletRefunds/UserWalletLedger và UI PayOS/admin đối soát. Phụ thuộc: Task 1. Kiểm thử cả hai yêu cầu hoàn đồng thời và vừa nhận thêm tiền vừa duyệt hoàn.

## Task 3 — Sự cố trước giao có đường kết luận và hoàn tiền hoàn chỉnh

Description: thêm mode sự cố trước giao được admin kết luận dựa trên hồ sơ và nguồn carrier đã xác minh; không nới chung điều kiện hoàn sau giao.

Acceptance:
- Đơn trả trước bị lost/damage: admin duyệt hoàn thì tạo nghĩa vụ hợp lệ và hoàn tiền khách thật trả, tối đa phần còn có thể hoàn, không bắt nhận hàng trả từ buyer khi buyer chưa nhận.
- Đơn COD chưa thu tiền không cộng ví/hoàn tiền cho khách.
- Mất hàng: ghi xuất hao hụt đúng một lần và kết thúc reservation, không tăng hàng bán được. Hàng về kho nhưng hỏng: xử lý kiểm tra/cách ly; chỉ nhập lại hàng bán được khi có quyết định phù hợp.
- Không ghi doanh thu/giải phóng tiền shop như đơn đã giao thành công. Bồi thường carrier và trách nhiệm phí là các khoản riêng, có chứng từ.
- Hai bên nhận kết luận, lý do và tiến trình. Retry không hoàn hay ghi kho hai lần; không khóa/phạt tự động.

Files: OrderService.ApplyCarrierStatusAsync, AfterSalesService.RequestCore/ResolveComplaint, RefundSettlementService, InventoryMovement, carrier compensation và admin case UI. Phụ thuộc: quy tắc trạng thái/nguồn tiền, không cần chờ bảng receipt cho đơn đã có nguồn hợp lệ. Tách tiếp nhận/kết luận sự cố, chi hoàn và hạch toán kho thành các bước có test riêng.

## Task 4 — Cho vận đơn `exception` tiếp tục được xác minh

Description: exception là cần đối soát; worker/callback xác thực có thể tiếp nhận trạng thái tiến triển hợp lệ mới hơn. Kết luận admin và khoản giữ tranh chấp tiếp tục độc lập.

Acceptance:
- exception → GHN xác minh delivered mới hơn cập nhật vận đơn/giao nhận; không tự đóng hồ sơ hoặc giải phóng tiền khi còn tranh chấp.
- exception → lost/returned tiếp nhận đúng nhánh; callback cũ, giả, lặp không kéo lùi trạng thái hoặc ghi thu COD hai lần.
- Có hồ sơ/cảnh báo cần xử lý ngay khi exception, không đứng im không người phụ trách.

Files: GhnLifecycleRules, GhnFulfillmentService, OrderService và tests. Phụ thuộc: không. Ưu tiên triển khai sớm, thay đổi nhỏ nhưng phải giữ guard terminal thật.

## Task 5 — Polling và cảnh báo giao đi

Description: job kiểm tra vận đơn đang hoạt động có mã, theo lịch riêng; không chờ callback duy nhất. Có thao tác admin yêu cầu đối chiếu lại, không nhập tùy ý kết quả delivered.

Acceptance:
- Mất callback vẫn khôi phục từ GHN detail đã xác thực, đi qua cùng quy tắc xử lý với callback.
- Poll và callback đồng thời không tiêu thụ kho, thu COD, ghi phí/điểm/quyết toán hai lần; provider version cũ bị bỏ.
- Backoff, giới hạn batch/tần suất, lease và timeout; không có vòng lặp gọi GHN liên tục. Một bản ghi lỗi không chặn hàng đợi.
- Quá lâu chưa lấy/giao được thì cảnh báo và đưa admin đối soát theo trách nhiệm thực tế; không tự hoàn tiền, kết luận lỗi hoặc phạt shop.

Files: GhnFulfillmentService phần xử lý dùng chung, CommerceDeliveryWorker/job chuyên biệt, Shipments scheduling và admin action. Phụ thuộc: Task 4 và schema lịch kiểm tra được duyệt.

## Thứ tự và bàn giao

Thứ tự đề xuất: Task 4 → Task 3 → Task 1 → Task 2 → Task 5; Task 1 và Task 2 phải triển khai cùng hợp đồng nguồn tiền trước khi bật đường hoàn thiếu/thừa. Mỗi nhóm cập nhật schema/API/UI cần feature/rollout guard để không để hệ thống chỉ hoàn được một nửa quy trình.

- Chuyển năm ca tái hiện sang kiểm thử hồi quy và bổ sung cạnh tranh giao dịch, split-order, đủ/thiếu/thừa, kỳ khóa, COD chưa thu và carrier thất lạc/hỏng.
- Chạy lại 17 smoke test hiện có cùng nhóm wallet/returns bị ảnh hưởng; build/publish backend và kiểm tra UI desktop/mobile.
- Migration chỉ thử DB cô lập; schema và cách xử lý dữ liệu cũ phải được thông báo/duyệt trước triển khai. Không gọi gateway/carrier thật khi thử.
- Cập nhật handoff và commit theo nhóm thay đổi có thể kiểm tra, chưa push/deploy.
