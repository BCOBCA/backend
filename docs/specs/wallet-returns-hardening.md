# Đề xuất sửa logic ví và hoàn hàng

Trạng thái: người dùng đã duyệt kế hoạch và schema ngày 12/12/2026; triển khai theo từng nhóm và thử migration trên DB cô lập. Phạm vi dựa trên báo cáo `review.md` và 10 tình huống đã tái hiện.

## Quy tắc chung

- Trạng thái xét xử của admin và trạng thái kiện hàng là hai thông tin độc lập. Kết quả GHN không được tự thay đổi kết luận hoặc yêu cầu bổ sung bằng chứng.
- Mọi chuyển trạng thái quan trọng đi qua quy tắc dùng chung, kiểm tra quyền, điều kiện và transaction. Không giữ transaction DB mở trong lúc gọi GHN.
- Tiền ghi nhận, tiền thực được ngân hàng xác nhận và tiền đã cam kết phải được kiểm soát riêng. Không trừ hai lần phần ngân sách đã giữ.
- Giữ chính sách bảy ngày để gửi yêu cầu, không phạt/khóa người mua tự động. Quá hạn xử lý chuyển admin; không tự hoàn tiền hoặc bác yêu cầu.
- Chỉ có một admin: không thêm quy trình duyệt hai người.

## Schema đã được duyệt trước triển khai

Không đề xuất thêm bảng mới.

| Đối tượng | Thay đổi | Mục đích |
|---|---|---|
| Refunds | Thêm `StageDueAt` nullable timestamp | Hạn cho bước xử lý hiện tại; `ShopResponseDueAt` tiếp tục giữ hạn phản hồi ban đầu |
| ReturnShipments | Thêm `AttemptNumber` integer, mặc định 1 | Số phiên bản vận đơn vật lý; khác với số lần retry HTTP `CreationAttempts` |
| ReturnShipments indexes | Thay unique RefundId bằng unique (RefundId, AttemptNumber), thêm unique có điều kiện cho một vận đơn đang hoạt động trên mỗi RefundId | Giữ lịch sử các vận đơn đã kết thúc, cho phép vận đơn thay thế hợp lệ và chặn hai vận đơn cùng hoạt động |

- Chuẩn hóa trạng thái kết thúc trước khi định nghĩa index vận đơn hoạt động. `delivery_fail` vẫn là trạng thái có thể tiếp tục giao, không kết thúc bản ghi.
- Một vận đơn có thể retry mạng nhiều lần mà giữ nguyên AttemptNumber và ClientReference. Chỉ tạo phiên bản mới khi vận đơn cũ đã được xác minh kết thúc/hủy và hồ sơ cho phép tiếp tục.
- Backfill AttemptNumber=1 cho bản ghi cũ; chuyển hạn phù hợp sang StageDueAt theo trạng thái. Hồ sơ đã về hàng nhưng thiếu mốc/hạn đáng tin cậy phải được gắn cờ rà soát, không tự phạt shop bằng hạn cũ.
- Bản ghi FAILED cũ không còn lưu đủ trạng thái GHN gốc phải được đánh dấu cần đối soát. Không mặc định đó là vận đơn đã hủy để cho tạo mới; không gọi GHN bên trong migration.
- Tạo migration mới; không sửa migration đã commit. Chỉ thử DB cô lập. Chưa áp dụng DB chính.
- ReasonCode và RestockReturnedItems đã có cột; không cần thêm lại. Thu hồi tiền dùng PlatformWalletCashReceipts và nhật ký hiện có.

## 1. Hoàn tất hoàn tiền vào ví — ưu tiên cao

**Thay đổi:** thêm endpoint riêng, ví dụ `POST /api/admin/refunds/{id}/complete-wallet`, nối nút admin tới endpoint này. Endpoint kiểm tra quyền admin, destination, trạng thái duyệt, điều kiện nhận hàng khi cần, tranh chấp đang mở và thực hiện chung quy trình sổ cái hiện có.

**Đạt khi:** yêu cầu hợp lệ được cộng ví đúng một lần, refund hoàn tất và giải phóng/đối soát giữ tiền đúng; gọi lặp không cộng thêm; buyer/shop không thể thực hiện.

**Xác minh:** kiểm thử xuyên controller → service → DB → giao dịch ví, gồm idempotency và hai yêu cầu đồng thời. Các quy trình chuyển khoản gốc vẫn giữ kiểm soát hiện tại.

**Phụ thuộc:** không; sau đó nối quyết định nhập kho ở mục 7.

## 2. Bảo vệ trạng thái xét xử — ưu tiên cao

**Thay đổi:** worker cập nhật trạng thái vận đơn, thời điểm nhận và lịch sử. Chỉ chuyển bước hồ sơ nếu bước hiện tại cho phép; giữ nguyên trạng thái chờ admin/bổ sung bằng chứng. Shop không được duyệt khi còn tranh chấp chưa có kết luận.

**Đạt khi:** chuỗi admin REQUEST_EVIDENCE → GHN delivered vẫn chờ admin; shop không thể tự chuyển APPROVED; admin vẫn có thể đọc bằng chứng nhận hàng và đưa quyết định tiếp theo.

**Xác minh:** chuyển 2 tình huống ghi đè/duyệt sai thành kiểm thử hồi quy, thêm cập nhật GHN trễ/lặp và quyết định admin chạy đồng thời.

**Phụ thuộc:** không.

## 3. Dừng vận đơn sau khi đóng hồ sơ — ưu tiên cao

**Thay đổi:** hồ sơ đóng không được phát sinh yêu cầu tạo vận đơn mới. Job chưa gửi được hủy; job đã/đang gửi phải đối soát mã GHN, xử lý hủy hoặc sự cố theo trạng thái thực. Kết quả chưa rõ không được coi là chưa tạo. Nếu đang có thao tác bên ngoài chưa xác minh, dùng trạng thái xử lý hủy/đối soát hiện có trong các cột trạng thái thay vì giả định đã hủy thành công.

**Đạt khi:** bác hồ sơ trước khi gửi không gọi create; bác trong lúc gửi không tạo vận đơn thứ hai và không bỏ quên kết quả lần gửi đầu; phí thực phát sinh vẫn có nguồn xử lý.

**Xác minh:** fake GHN timeout, trả kết quả muộn, admin bác trong lúc worker đang giữ lease. Không gọi GHN thật.

**Phụ thuộc:** mục 2.

## 4. Ngăn affiliate cam kết ngân sách chưa có tiền bảo đảm — ưu tiên cao

**Thay đổi:** đảo chi phí khi hoàn đơn chưa tự khôi phục quyền cấp tài trợ nếu tiền còn là khoản phải thu. Kiểm tra khoản giữ có đủ tiền bảo đảm ngay tại transaction chốt cam kết; cờ IsFunded cũ không phải bằng chứng đủ vốn vĩnh viễn. Phần tài trợ đã giữ phải được tính một lần.

**Đạt khi:** vốn đã chi, hoàn đơn tạo khoản phải thu nhưng chưa thu hồi thì chương trình không cấp thêm phần tài trợ sàn. Sau khi có khoản thực thu hồi hoặc bổ sung vốn đã xác minh, tài trợ mới hoạt động đúng hạn mức. Phần hoa hồng shop hợp lệ vẫn xử lý theo chính sách hiện có.

**Xác minh:** trường hợp affiliate đã rút tiền, hoàn đơn tạo nợ; hoàn một phần; thu hồi một phần; hai checkout cùng cam kết.

**Phụ thuộc:** không; phối hợp với mục 10.

### Kiểm tra sau nhóm ưu tiên cao

Chạy lại bốn tình huống lỗi, kiểm thử API và cạnh tranh giao dịch; build backend/admin; rà soát rằng worker không ra kết luận tài chính thay admin. Chưa thực hiện nghiệp vụ bên ngoài.

## 5. Hạn xử lý theo từng bước

**Thay đổi:** dùng StageDueAt cho xác nhận của shop, chuẩn bị vận đơn và kiểm tra sau nhận hàng. Hạn kiểm tra bắt đầu từ lúc xác minh giao hoàn, không dùng lại hạn phản hồi ban đầu. Thời gian vận chuyển không tự bị tính là shop chậm phản hồi; quá hạn lấy/giao hàng cần thông báo và chuyển xử lý theo bên chịu trách nhiệm.

**Đạt khi:** hàng hoàn về sau vài ngày vẫn có hạn kiểm tra đúng; không lập tức báo quá hạn bằng mốc cũ. Chạy lại cùng sự kiện GHN không gia hạn thêm mãi.

**Xác minh:** kiểm thử các mốc trước/đúng/sau hạn, giao hoàn sau hạn ban đầu và callback trùng. Dùng thời gian kiểm thử kiểm soát được.

**Phụ thuộc:** schema, mục 2.

## 6. Khôi phục vận đơn thất bại đúng cách

**Thay đổi:** tiếp tục theo dõi delivery_fail và các trạng thái tạm thời; xử lý sự cố kết thúc qua admin. Với hủy/kết thúc đã xác minh, cho phép yêu cầu vận đơn thay thế có AttemptNumber mới, lưu nguyên bản ghi cũ và mã tham chiếu ổn định cho từng phiên bản. Không tạo vận đơn mới khi kết quả phiên bản cũ còn chưa rõ.

**Đạt khi:** delivery_fail → delivered vẫn được nhận; tạo lại hợp lệ không trả về một bản ghi FAILED vô dụng; phí của từng vận đơn được ghi đúng nguồn, không đè lịch sử.

**Xác minh:** giao lại thành công, hủy có xác minh, timeout chưa rõ kết quả, tạo lại đồng thời và nhiều hóa đơn vận đơn.

**Phụ thuộc:** schema, mục 2–3.

## 7. Giữ đúng quyết định nhập lại kho

**Thay đổi:** lưu lựa chọn nhập kho ở bước admin duyệt; bước hoàn tất dùng quyết định đã lưu. Chỉ nhập kho cho hàng thực đã nhận và được phép bán lại; hoàn phí/hoàn tiền không nhận hàng không được tự nhập kho.

**Đạt khi:** lựa chọn true/false được giữ xuyên màn hình và API; số lượng đúng dòng hoàn; gọi lặp không nhập thêm hàng.

**Xác minh:** hoàn một phần, hoàn toàn bộ, hàng hỏng không nhập kho, hoàn phí vận chuyển và hoàn tất lặp.

**Phụ thuộc:** mục 1–2; dùng cột hiện có.

## 8. Cấp vốn voucher lịch sử theo phần còn nghĩa vụ

**Thay đổi:** tính khoản cần giữ từ lượt chưa dùng, phân bổ từng đơn và chi phí đã ghi nhận trước khi kiểm tra số dư. Tách thao tác cấp vốn lịch sử khỏi cách tính tổng mức phơi nhiễm khi phát hành voucher mới.

**Đạt khi:** 10 lượt ×1.000đ, đã dùng 9, ví còn 1.000đ thì cấp vốn thành công và chỉ giữ 1.000đ. Các đơn mở vẫn giữ đúng phần chưa ghi nhận chi phí, bao gồm checkout nhiều shop.

**Xác minh:** voucher gần hết lượt, hết hạn nhưng còn đơn mở, split order, invoice vận chuyển bằng 0 và COD hoàn chưa thu tiền.

**Phụ thuộc:** không; không cần schema mới.

## 9. Lưu đúng mã lý do qua API

**Thay đổi:** bổ sung ReasonCode vào request DTO, ánh xạ tới ReturnCaseInput và kiểm tra giá trị. Giữ OTHER cho dữ liệu lịch sử phù hợp.

**Đạt khi:** lựa chọn DAMAGED được lưu DAMAGED; mã ngoài danh sách bị từ chối; bằng chứng vẫn phải thuộc người gửi.

**Xác minh:** kiểm thử payload/controller thực, các mã hợp lệ và không hợp lệ, kèm một luồng gửi từ giao diện.

**Phụ thuộc:** không; cột đã có.

## 10. Tách điều chỉnh sổ và thu hồi tiền thực

**Thay đổi đề xuất:** phân biệt bản ghi nhầm một khoản chưa thực chuyển với khoản đã thật sự chi/rút. Bút toán đảo giữ lịch sử sổ; tiền được phép chi chỉ phục hồi theo kết quả đối chiếu chứng từ/thu hồi đã xác minh. Ghi nguồn, số tiền, mã/chứng từ, người xác nhận và thời gian; cap và chống trùng theo nguồn qua các loại xác nhận.

**Đạt khi:** đảo khoản đã thực chi chưa thu hồi không cấp thêm khả dụng ngân hàng; thu hồi một phần chỉ tăng phần đó; đối chiếu sửa ghi nhầm không bị cộng hai lần. Một admin vẫn có thể xử lý, nhưng có dấu vết đầy đủ.

**Xác minh:** khoản chi thật, bản ghi nhầm, thu hồi một phần/toàn bộ, mã ngân hàng trùng và điều chỉnh lặp.

**Phụ thuộc:** phối hợp với mục 4; ưu tiên tận dụng PlatformWalletCashReceipts và nhật ký hiện có.

## Hoàn tất và bàn giao

- Chuyển các tình huống tái hiện thành kiểm thử hồi quy trong repository.
- Kiểm thử chuỗi buyer gửi lý do/bằng chứng → shop phản hồi/khiếu nại → admin quyết định → vận đơn hoàn → kiểm tra hàng → hoàn ví/tồn kho/giải phóng giữ tiền.
- Bao phủ HTTP/controller, worker, timeout, idempotency và cạnh tranh giao dịch; không chỉ gọi service trực tiếp.
- Chạy các bộ kiểm thử liên quan hiện có, typecheck/lint/build ba giao diện và backend Release publish. Kiểm tra UI desktop/mobile.
- Cập nhật handoff và chia commit theo các thay đổi nghiệp vụ có thể kiểm tra. Không tự push, deploy hoặc áp dụng migration vào DB chính.
