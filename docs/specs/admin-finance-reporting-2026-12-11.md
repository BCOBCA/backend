# KIỂM TRA VÀ HOÀN THIỆN MODULE QUẢN LÝ TÀI CHÍNH ADMIN SÀN THƯƠNG MẠI ĐIỆN TỬ

## 1. Mục tiêu

Kiểm tra toàn bộ module tài chính hiện tại của Admin, sau đó thiết kế lại giao diện, chuẩn hóa cách truy vấn, tổng hợp, phân loại và hiển thị số liệu tài chính để Admin có thể:

- Theo dõi tổng tiền khách hàng đã thanh toán.
- Phân biệt thanh toán online và thanh toán COD.
- Theo dõi doanh thu phí sàn và các khoản chi phí của sàn.
- Theo dõi tình hình đối soát với đơn vị vận chuyển GHN.
- Theo dõi tiền chờ quyết toán và tiền đã quyết toán cho cửa hàng.
- Theo dõi các khoản hoàn tiền, tranh chấp và công nợ.
- Theo dõi dòng tiền thực tế.
- Thống kê tài chính chính xác theo ngày, tháng, quý, năm hoặc khoảng thời gian tùy chỉnh.
- Hỗ trợ kiểm tra, đối soát và lập báo cáo tài chính cuối kỳ.

## 2. Giới hạn phạm vi chỉnh sửa — BẮT BUỘC

Đây là yêu cầu hoàn thiện module báo cáo và hiển thị tài chính dành riêng cho Admin, KHÔNG phải yêu cầu thay đổi nghiệp vụ tài chính của toàn hệ thống.

### Tuyệt đối không được thay đổi:

- Logic đặt hàng của người dùng.
- Logic tạo đơn hàng.
- Logic thanh toán online.
- Logic thanh toán COD.
- Logic tích hợp cổng thanh toán và xử lý webhook.
- Logic xác nhận đơn hàng của cửa hàng.
- Logic giao hàng và tích hợp GHN.
- Logic cập nhật trạng thái đơn hàng.
- Logic hủy đơn, trả hàng, hoàn tiền và khiếu nại.
- Logic áp dụng voucher sàn và voucher cửa hàng.
- Logic tính phí sàn hiện tại.
- Logic tính phí vận chuyển.
- Logic tính hoa hồng Affiliate.
- Logic cộng, trừ tiền trong ví người dùng.
- Logic cộng, trừ tiền trong ví cửa hàng.
- Logic quyết toán tự động sau 7 ngày.
- Logic yêu cầu rút tiền và xử lý rút tiền.
- Các background job, scheduled job và webhook đang hoạt động.
- Giao diện và chức năng tài chính bên người dùng và Seller.

Không tự ý thay đổi công thức tính tiền của đơn hàng, không sửa số dư ví, không cập nhật lại dữ liệu giao dịch cũ và không tạo giao dịch tài chính mới chỉ để phục vụ việc hiển thị báo cáo.

### Phạm vi được phép chỉnh sửa:

- Frontend trang tài chính Admin.
- Các trang chi tiết báo cáo tài chính Admin.
- API đọc và thống kê tài chính dành riêng cho Admin.
- DTO, ViewModel phục vụ báo cáo Admin.
- Các service truy vấn, tổng hợp dữ liệu tài chính Admin.
- Bộ lọc, biểu đồ, bảng thống kê và chức năng xuất báo cáo.
- Tối ưu truy vấn dữ liệu phục vụ báo cáo.

Ưu tiên sử dụng cơ sở dữ liệu, bảng giao dịch và các trường dữ liệu hiện có.

Không thay đổi database schema, không tạo migration và không thay đổi các service nghiệp vụ dùng chung nếu chưa được yêu cầu và phê duyệt.

Nếu phát hiện nghiệp vụ hiện tại có sai sót, chỉ ghi nhận vấn đề trong báo cáo kết quả, không tự ý sửa ngoài phạm vi.

## 3. Kiểm tra hệ thống hiện tại trước khi triển khai

Trước khi chỉnh sửa, cần phân tích toàn bộ các nguồn dữ liệu liên quan:

- Đơn hàng và chi tiết đơn hàng.
- Giao dịch thanh toán online.
- Giao dịch thanh toán COD.
- Giao dịch hoàn tiền.
- Dữ liệu vận chuyển GHN.
- Dữ liệu đối soát GHN.
- Dữ liệu quyết toán đơn hàng.
- Lịch sử giao dịch ví cửa hàng.
- Yêu cầu rút tiền.
- Phí sàn.
- Voucher sàn và voucher cửa hàng.
- Hoa hồng Affiliate.
- Khiếu nại và tranh chấp.
- Công nợ và các giao dịch điều chỉnh nếu có.

Xác định chính xác:

- Nguồn dữ liệu gốc của từng khoản tiền.
- Trạng thái giao dịch nào được xem là thành công.
- Thời điểm phát sinh thực tế của từng khoản.
- Thời điểm quyết toán.
- Thời điểm tiền thực sự được nhận hoặc chuyển đi.
- Các khoản có nguy cơ bị tính trùng.
- Các trường hợp dữ liệu bị thiếu hoặc chưa đủ để thống kê.

Không giả định tên bảng, tên entity hoặc tên thuộc tính. Phải đọc source code và database model thực tế trước khi triển khai.

Không sử dụng dữ liệu giả, số liệu hardcode hoặc công thức suy diễn không có căn cứ.

---

# 4. Thiết kế lại trang Tổng quan tài chính

Giữ nguyên phong cách thiết kế Admin hiện tại của hệ thống Báo chí Online BCA:

- Màu chủ đạo đỏ.
- Sidebar hiện tại.
- Header hiện tại.
- Nền trang xám sáng.
- Card màu trắng.
- Border nhẹ.
- Bo góc vừa phải.
- Font chữ đồng nhất với toàn hệ thống.
- Giao diện chuyên nghiệp, gọn gàng, dễ theo dõi.

Không thiết kế lại toàn bộ Admin ngoài phạm vi module tài chính.

## 4.1. Header và bộ lọc thời gian

Hiển thị:

- Tiêu đề: Tổng quan tài chính.
- Mô tả: Theo dõi tình hình tài chính toàn sàn.
- Bộ lọc thời gian.
- Thời điểm cập nhật dữ liệu gần nhất.
- Nút xuất báo cáo.

Các lựa chọn thời gian:

- Hôm nay.
- Hôm qua.
- 7 ngày gần nhất.
- 30 ngày gần nhất.
- Tháng này.
- Tháng trước.
- Quý này.
- Quý trước.
- Năm nay.
- Năm trước.
- Tùy chỉnh khoảng thời gian.

Mặc định chọn tháng hiện tại.

Sử dụng múi giờ Việt Nam UTC+7 khi xác định kỳ báo cáo.

Nếu chọn tháng hiện tại chưa kết thúc, hiển thị rõ số liệu thực tế được cập nhật đến thời điểm hiện tại.

Không thống kê dữ liệu tương lai.

## 4.2. Khối Thanh toán đơn hàng

Thiết kế thành một card lớn toàn chiều rộng.

Hàng đầu gồm 3 chỉ tiêu chính:

1. Tổng tiền khách thanh toán.
2. Thanh toán online.
3. Thanh toán COD.

Hàng bên dưới gồm:

1. Tổng tiền đã hoàn khách.
2. Tiền thanh toán sau hoàn tiền.

### Quy tắc hiển thị

**Tổng tiền khách thanh toán:**

Tổng tiền online đã thanh toán thành công cộng tổng tiền COD đã thu hộ thành công trong kỳ.

**Thanh toán online:**

- Ghi nhận khi giao dịch thanh toán online thành công.
- Không cần chờ giao hàng thành công.
- Không tính giao dịch đang chờ, thất bại hoặc hết hạn.
- Không tính trùng nếu webhook được gọi nhiều lần.

**Thanh toán COD:**

- Không ghi nhận ngay khi khách đặt hàng.
- Chỉ ghi nhận khi có dữ liệu xác nhận đã thu COD thành công.
- Không phụ thuộc vào việc GHN đã chuyển tiền về sàn hay chưa.
- Nếu hệ thống hiện tại sử dụng trạng thái giao hàng thành công làm căn cứ xác nhận COD đã thu, sử dụng đúng quy tắc hiện có và ghi rõ nguồn dữ liệu.

**Tổng tiền đã hoàn khách:**

- Chỉ tính giao dịch hoàn tiền thực sự thành công.
- Bao gồm hoàn toàn bộ và hoàn một phần.
- Không tính yêu cầu hoàn tiền đang chờ xử lý.
- Không tính khoản COD chưa thu tiền như một khoản hoàn tiền thực tế.

**Tiền thanh toán sau hoàn tiền:**

Tổng tiền khách thanh toán trong kỳ trừ tổng tiền đã hoàn khách trong kỳ.

Chỉ tiêu này không phải doanh thu của sàn và cũng không phải số dư tiền mặt của sàn.

Nếu tiền hoàn trong kỳ thuộc các đơn thanh toán từ kỳ trước thì vẫn ghi nhận theo ngày hoàn thực tế.

Không ép giá trị âm thành 0.

## 4.3. Khối Doanh thu và chi phí của sàn

Thiết kế thành một card lớn với hai chỉ tiêu nổi bật:

- Phí sàn đã quyết toán.
- Tổng chi phí sàn.

Phí sàn sử dụng màu xanh nhẹ, chi phí sử dụng màu đỏ nhẹ.

Bên dưới hiển thị các khoản chi phí:

- Voucher sàn tài trợ.
- Phí vận chuyển sàn chịu.
- Hoa hồng Affiliate sàn chịu.
- Phí cổng thanh toán nếu có.
- Chi phí vận chuyển hoàn hàng do sàn chịu nếu có.
- Chi phí khác có dữ liệu thực tế nếu có.

Cuối card hiển thị:

**Chênh lệch phí sàn và chi phí đã ghi nhận.**

Công thức:

Chênh lệch = Phí sàn đã quyết toán - Tổng chi phí sàn đã ghi nhận.

Không gọi chỉ tiêu này là lợi nhuận ròng hoặc lợi nhuận sau thuế vì có thể chưa bao gồm toàn bộ chi phí vận hành doanh nghiệp và nghĩa vụ thuế.

### Quy tắc ghi nhận phí sàn

- Sử dụng dữ liệu phí sàn thực tế của các đơn đã quyết toán.
- Thống kê theo thời điểm quyết toán.
- Không cộng phí sàn chỉ vì đơn hàng mới được đặt.
- Không tự tính lại phí sàn của các đơn hàng cũ theo cấu hình phí hiện tại.
- Sử dụng mức phí đã được ghi nhận tại thời điểm phát sinh nghiệp vụ.
- Nếu có giao dịch điều chỉnh hoặc hoàn phí sàn thì phải thống kê riêng hoặc phản ánh vào giá trị phí sàn sau điều chỉnh.
- Không thay đổi logic thu phí sàn hiện tại.

### Quy tắc ghi nhận voucher

Phải phân biệt rõ:

- Voucher cửa hàng: Chi phí do cửa hàng chịu.
- Voucher sàn: Chi phí do sàn chịu.

Không cộng voucher cửa hàng vào chi phí sàn.

Không lấy voucher sàn trừ trực tiếp vào chỉ tiêu phí sàn.

Không tự ý tính lại số tiền cửa hàng được nhận.

Nếu đơn hàng sử dụng đồng thời voucher sàn và voucher cửa hàng, phải lấy đúng giá trị tài trợ của từng bên từ dữ liệu hiện có.

Các khoản voucher đã được hoàn hoặc điều chỉnh phải được phản ánh đúng theo dữ liệu giao dịch.

### Quy tắc ghi nhận phí vận chuyển

- Sử dụng chi phí vận chuyển thực tế do sàn chịu.
- Bao gồm phí giao hàng và phí hoàn hàng nếu thuộc trách nhiệm của sàn.
- Không mặc định toàn bộ phí GHN đều là chi phí của sàn nếu có khoản do cửa hàng hoặc khách hàng chịu.
- Ghi nhận theo thời điểm phát sinh nghĩa vụ chi phí có căn cứ trong hệ thống.
- Không phụ thuộc vào thời điểm sàn thanh toán tiền cho GHN.

### Quy tắc ghi nhận Affiliate

- Chỉ thống kê khoản hoa hồng thuộc trách nhiệm chi trả của sàn.
- Sử dụng dữ liệu hoa hồng thực tế đã được ghi nhận hợp lệ.
- Không tính hoa hồng dự kiến của đơn chưa đủ điều kiện.
- Không tính trùng hoa hồng khi đã được cộng vào ví người dùng.
- Phân biệt hoa hồng đã ghi nhận và tiền hoa hồng thực tế đã chi trả nếu hệ thống có dữ liệu.

Không tạo thêm chi phí hoặc giao dịch mới nếu dữ liệu hiện tại chưa hỗ trợ.

## 4.4. Khối Đối soát GHN

Thiết kế thành card riêng, chia rõ hai phần.

### Phần A — Phát sinh trong kỳ

Hiển thị:

- Tổng COD GHN đã thu hộ.
- Tổng COD GHN đã chuyển về sàn.
- Tổng phí dịch vụ GHN phát sinh.
- Tổng phí dịch vụ đã thanh toán cho GHN.

Phí dịch vụ GHN có thể bao gồm:

- Phí giao hàng.
- Phí hoàn hàng.
- Phụ phí khác nếu có.

### Phần B — Công nợ tại thời điểm báo cáo

Hiển thị:

- GHN còn phải chuyển COD cho sàn.
- Sàn còn phải thanh toán phí dịch vụ GHN.

Công thức đối soát:

COD còn phải thu cuối kỳ = COD còn phải thu đầu kỳ + COD thu hộ phát sinh trong kỳ - COD đã nhận trong kỳ ± Các khoản điều chỉnh hợp lệ.

Phí GHN còn phải trả cuối kỳ = Phí còn phải trả đầu kỳ + Phí phát sinh trong kỳ - Phí đã thanh toán trong kỳ ± Các khoản điều chỉnh hợp lệ.

Bắt buộc tính số dư đầu kỳ.

Không chỉ lấy COD phát sinh trong tháng trừ COD đã nhận trong tháng vì tiền GHN chuyển về có thể thuộc các đơn hàng của tháng trước.

Nếu có cơ chế cấn trừ theo dữ liệu đối soát thực tế, phải phản ánh đúng giao dịch cấn trừ hiện có và không tính hai lần.

Không tự động cấn trừ công nợ nếu nghiệp vụ hiện tại không có cơ chế này.

Không sửa quy trình đối soát hoặc tích hợp GHN.

## 4.5. Khối Tài chính cửa hàng

Chia thành hai nhóm.

### Phát sinh trong kỳ

- Tổng tiền đã quyết toán vào ví cửa hàng.
- Tổng tiền đã chuyển khoản cho cửa hàng.

### Tại thời điểm báo cáo

- Tiền chờ quyết toán cho cửa hàng.
- Tiền đang yêu cầu rút.

### Quy tắc hiển thị

**Tiền chờ quyết toán:**

- Là khoản tiền cửa hàng dự kiến được nhận từ các đơn đã giao thành công nhưng chưa được quyết toán.
- Bao gồm các đơn đang trong thời gian giữ tiền theo chính sách 7 ngày.
- Các khoản đang bị tạm giữ do tranh chấp phải được phân loại rõ để tránh cộng trùng.
- Không bao gồm đơn mới đặt hoặc đang vận chuyển.
- Không bao gồm đơn đã quyết toán.
- Sử dụng giá trị quyết toán thực tế hoặc giá trị dự kiến đã được hệ thống xác định.

**Tiền đã quyết toán vào ví cửa hàng:**

- Chỉ ghi nhận khi hệ thống thực sự đã cộng tiền quyết toán vào ví cửa hàng.
- Thống kê theo thời điểm quyết toán.
- Không mặc định đơn giao thành công đủ 7 ngày là đã quyết toán nếu giao dịch cộng ví chưa thành công.
- Không phụ thuộc vào việc GHN đã chuyển COD về sàn hay chưa.

**Tiền đang yêu cầu rút:**

- Tổng giá trị yêu cầu rút tiền chưa hoàn tất theo các trạng thái thực tế của hệ thống.
- Không tính yêu cầu đã bị từ chối, đã hủy hoặc đã chuyển khoản thành công.

**Tiền đã chuyển khoản cho cửa hàng:**

- Chỉ ghi nhận khi giao dịch chuyển tiền thực tế được xác nhận thành công.
- Không tính yêu cầu mới tạo.
- Không tính yêu cầu chỉ mới được Admin duyệt nhưng chưa chuyển tiền.

Không hiển thị tổng số dư ví khả dụng của tất cả cửa hàng trên trang tổng quan.

Không sửa logic ví, quyết toán hoặc rút tiền hiện tại.

## 4.6. Khối Hoàn tiền và công nợ

Hiển thị 3 chỉ tiêu:

- Tiền chờ hoàn khách.
- Tiền đang bị giữ do tranh chấp.
- Công nợ cần thu hồi từ cửa hàng.

### Tiền chờ hoàn khách

Chỉ thống kê các khoản đã xác định nghĩa vụ hoàn tiền nhưng chưa hoàn tất.

Không mặc định mọi yêu cầu khiếu nại đều là khoản phải hoàn tiền.

### Tiền đang bị giữ do tranh chấp

Chỉ thống kê khoản tiền thực tế đang bị giữ hoặc chưa được giải ngân do khiếu nại, tranh chấp.

Không lấy toàn bộ giá trị đơn hàng nếu tranh chấp chỉ liên quan đến một phần đơn hàng.

Nếu khoản này đã nằm trong tiền chờ quyết toán thì phải ghi chú rõ đây là một phần của tiền chờ quyết toán, không cộng hai khoản thành tổng nghĩa vụ phải trả.

### Công nợ cần thu hồi từ cửa hàng

Chỉ hiển thị khi có dữ liệu công nợ thực tế, ví dụ:

- Khoản cần thu hồi sau khi đã quyết toán.
- Khoản cần thu hồi sau khi cửa hàng đã rút tiền.
- Khoản điều chỉnh tài chính.
- Khoản chưa được cấn trừ.

Không tự động tạo công nợ hoặc suy diễn công nợ từ trạng thái đơn hàng.

## 4.7. Khối Dòng tiền thực tế

Bổ sung một card theo dõi tiền thực tế nhận được và tiền thực tế đã chi trả.

### Tiền thực nhận

- Tiền online thực tế được chuyển về tài khoản của sàn nếu có dữ liệu.
- Tiền COD thực tế GHN đã chuyển về.
- Các khoản thu hồi công nợ thực tế nếu có.

### Tiền thực chi

- Tiền đã chuyển khoản cho cửa hàng.
- Tiền đã thanh toán cho GHN.
- Tiền đã hoàn trả khách hàng.
- Tiền Affiliate thực tế đã chi trả.
- Các khoản chi khác có dữ liệu thực tế.

Hiển thị tổng tiền thực nhận, tổng tiền thực chi và chênh lệch dòng tiền trong kỳ.

Không nhầm tiền khách thanh toán thành công với tiền đã được cổng thanh toán chuyển về tài khoản ngân hàng của sàn.

Không tính giao dịch cộng ví nội bộ là giao dịch tiền mặt thực chi.

Không tính voucher tài trợ thành một giao dịch tiền mặt độc lập nếu khoản đó đã nằm trong số tiền thanh toán cho cửa hàng.

Nếu hệ thống chưa có đủ dữ liệu đối soát ngân hàng hoặc cổng thanh toán, không hiển thị số dư ngân hàng hoặc dòng tiền giả định.

Hiển thị trạng thái chưa có dữ liệu hoặc chưa hỗ trợ thống kê đối với chỉ tiêu chưa đủ căn cứ.

---

# 5. Biểu đồ tài chính

Thiết kế biểu đồ gọn gàng, dễ đọc, không tạo quá nhiều biểu đồ gây rối giao diện.

## 5.1. Biểu đồ thanh toán đơn hàng

Sử dụng biểu đồ cột chồng hoặc biểu đồ cột nhóm.

Hiển thị:

- Thanh toán online.
- Thanh toán COD.

Cho phép xem tooltip:

- Ngày hoặc kỳ thống kê.
- Tổng tiền thanh toán.
- Tiền online.
- Tiền COD.

## 5.2. Biểu đồ doanh thu và chi phí

Hiển thị:

- Phí sàn đã quyết toán.
- Chi phí sàn đã ghi nhận.

Không sử dụng tổng tiền khách thanh toán làm doanh thu của sàn.

## 5.3. Quy tắc hiển thị biểu đồ

- Khoảng thời gian ngắn: Thống kê theo ngày.
- Khoảng thời gian dài: Có thể nhóm theo tuần hoặc tháng.
- Không có dữ liệu thì hiển thị trạng thái trống phù hợp.
- Không hiển thị ngày tương lai như đã có phát sinh.
- Định dạng tiền Việt Nam.
- Responsive theo kích thước màn hình.

---

# 6. Bố cục giao diện tổng thể

Sắp xếp theo thứ tự:

**Hàng 1:** Header, bộ lọc thời gian và nút xuất báo cáo.

**Hàng 2:** Card Thanh toán đơn hàng toàn chiều rộng.

**Hàng 3:** Card Doanh thu và chi phí của sàn chiếm khoảng 50% chiều rộng, card Đối soát GHN và card Tài chính cửa hàng chia đều phần còn lại.

**Hàng 4:** Card Hoàn tiền và công nợ, card Dòng tiền thực tế.

**Hàng 5:** Biểu đồ thanh toán đơn hàng và biểu đồ doanh thu, chi phí.

Có thể điều chỉnh tỷ lệ các card theo nội dung thực tế để tránh khoảng trắng thừa.

Yêu cầu UI/UX:

- Các card cùng hàng phải cân đối.
- Không tạo card quá cao khi có ít thông tin.
- Không để khoảng trắng lớn không cần thiết.
- Số tiền là nội dung nổi bật nhất.
- Nhãn thông tin ngắn gọn, dễ hiểu.
- Mỗi chỉ tiêu phức tạp có icon thông tin và tooltip giải thích.
- Các card có nút hoặc icon điều hướng đến trang chi tiết tương ứng.
- Không lạm dụng màu sắc.
- Không hiển thị phần trăm tăng trưởng nếu không có kỳ so sánh hợp lệ.
- Khi kỳ trước bằng 0, không hiển thị tỷ lệ tăng trưởng sai hoặc vô hạn.
- Không hiển thị badge “Mới” không có ý nghĩa nghiệp vụ.
- Có loading skeleton.
- Có trạng thái không có dữ liệu.
- Có trạng thái lỗi tải dữ liệu và nút thử lại.
- Responsive tốt trên desktop, laptop, tablet và mobile.

---

# 7. Hoàn thiện các trang chi tiết tài chính Admin

Ưu tiên tái sử dụng các trang hiện có. Không tạo thêm nhiều menu hoặc route trùng chức năng.

## 7.1. Chi tiết thanh toán đơn hàng

Hiển thị bảng:

- Mã giao dịch.
- Mã đơn hàng.
- Khách hàng.
- Cửa hàng.
- Phương thức thanh toán.
- Số tiền thanh toán.
- Số tiền đã hoàn.
- Trạng thái giao dịch.
- Thời điểm thanh toán.

Hỗ trợ tìm kiếm, lọc, phân trang, xem chi tiết và xuất báo cáo.

## 7.2. Chi tiết doanh thu và chi phí sàn

Hiển thị:

- Mã đơn hàng hoặc mã giao dịch.
- Cửa hàng liên quan.
- Loại khoản thu hoặc chi.
- Giá trị khoản tiền.
- Thời điểm phát sinh.
- Trạng thái ghi nhận.
- Thông tin điều chỉnh nếu có.

Cho phép lọc theo loại:

- Phí sàn.
- Voucher sàn.
- Phí vận chuyển.
- Affiliate.
- Phí thanh toán.
- Chi phí khác.

## 7.3. Chi tiết đối soát GHN

Hiển thị:

- Mã đơn hàng.
- Mã vận đơn.
- Tiền COD đã thu.
- Tiền COD đã chuyển về.
- Phí giao hàng.
- Phí hoàn hàng.
- Phí khác.
- Số tiền đã đối soát.
- Số tiền còn phải thu hoặc phải trả.
- Kỳ đối soát.
- Trạng thái đối soát.

Có bảng tổng hợp số dư đầu kỳ, phát sinh trong kỳ, đã thanh toán và số dư cuối kỳ.

## 7.4. Chi tiết tài chính cửa hàng

Hiển thị danh sách cửa hàng với:

- Avatar và tên cửa hàng.
- Tiền chờ quyết toán.
- Tiền đã quyết toán trong kỳ.
- Tiền đang yêu cầu rút.
- Tiền đã chuyển khoản trong kỳ.
- Công nợ cần thu hồi nếu có.

Khi xem chi tiết một cửa hàng, hiển thị các giao dịch liên quan, đơn hàng chờ quyết toán và lịch sử quyết toán.

Không thay đổi các thao tác tài chính đang có.

## 7.5. Chi tiết hoàn tiền và công nợ

Hiển thị:

- Mã giao dịch.
- Mã đơn hàng.
- Khách hàng hoặc cửa hàng liên quan.
- Loại khoản tiền.
- Số tiền.
- Lý do phát sinh.
- Trạng thái.
- Thời điểm phát sinh.
- Thời điểm hoàn tất.

Các trang chi tiết mới chỉ phục vụ theo dõi, tra cứu và báo cáo. Không bổ sung thao tác làm thay đổi dòng tiền hoặc trạng thái nghiệp vụ.

---

# 8. Chuẩn hóa cách thống kê theo thời gian

Đây là yêu cầu bắt buộc.

Không sử dụng ngày tạo đơn hàng làm điều kiện lọc chung cho toàn bộ số liệu tài chính.

Mỗi chỉ tiêu phải được thống kê theo thời điểm phát sinh tương ứng:

| Chỉ tiêu | Thời điểm thống kê |
|---|---|
| Thanh toán online | Ngày thanh toán thành công |
| Thanh toán COD | Ngày xác nhận thu COD |
| Hoàn tiền | Ngày hoàn tiền thành công |
| Phí sàn đã quyết toán | Ngày quyết toán |
| Voucher sàn | Ngày ghi nhận chi phí hợp lệ |
| Phí vận chuyển | Ngày ghi nhận nghĩa vụ chi phí |
| Hoa hồng Affiliate | Ngày ghi nhận hoa hồng hợp lệ |
| COD chuyển về | Ngày thực nhận COD |
| Thanh toán GHN | Ngày thanh toán thực tế |
| Quyết toán cửa hàng | Ngày cộng tiền quyết toán vào ví |
| Chuyển tiền cửa hàng | Ngày chuyển khoản thành công |
| Công nợ | Số dư tại thời điểm báo cáo |
| Tiền chờ quyết toán | Số dư tại thời điểm báo cáo |
| Tiền đang yêu cầu rút | Số dư tại thời điểm báo cáo |

Phải phân biệt hai loại chỉ tiêu:

### Chỉ tiêu phát sinh trong kỳ

Chỉ tính các giao dịch phát sinh trong khoảng thời gian được chọn.

Ví dụ: Thanh toán, hoàn tiền, phí sàn, chi phí, quyết toán, chuyển khoản.

### Chỉ tiêu số dư tại một thời điểm

Tính toàn bộ nghĩa vụ còn tồn tại đến thời điểm kết thúc báo cáo, bao gồm cả phát sinh từ các kỳ trước.

Ví dụ: Công nợ GHN, tiền chờ quyết toán, tiền đang yêu cầu rút và tiền chờ hoàn khách.

Nếu người dùng chọn kỳ báo cáo trong quá khứ, không được lấy trạng thái hiện tại để giả định đó là trạng thái tại cuối kỳ quá khứ.

Phải sử dụng lịch sử giao dịch, lịch sử trạng thái hoặc dữ liệu có mốc thời gian để tái dựng số dư lịch sử nếu hệ thống hỗ trợ.

Nếu chưa có đủ dữ liệu lịch sử, hiển thị rõ giới hạn thống kê và không tạo số liệu sai.

---

# 9. Kiểm tra đầy đủ các trường hợp nghiệp vụ

Chỉ kiểm tra kết quả thống kê và hiển thị. Không sửa quy trình xử lý các nghiệp vụ bên dưới.

## 9.1. Đơn hàng online

- Đặt hàng nhưng chưa thanh toán.
- Thanh toán thất bại.
- Thanh toán thành công nhưng shop chưa xác nhận.
- Shop đã xác nhận.
- Đang giao hàng.
- Giao hàng thành công.
- Đang trong thời gian giữ tiền 7 ngày.
- Đã quyết toán.
- Shop đã yêu cầu rút tiền.
- Shop đã nhận tiền thành công.

## 9.2. Đơn hàng COD

- Mới đặt hàng.
- Đang vận chuyển.
- Giao hàng thất bại.
- Khách từ chối nhận hàng.
- Giao hàng thành công và đã thu COD.
- GHN chưa chuyển COD về sàn.
- GHN đã chuyển COD về sàn.
- Đã quyết toán shop nhưng COD chưa về.
- Shop đã rút tiền thành công.

## 9.3. Hủy đơn và hoàn tiền

- Hủy đơn chưa thanh toán.
- Hủy đơn online đã thanh toán.
- Hủy đơn COD chưa thu tiền.
- Hủy đơn khi đang vận chuyển.
- Hoàn toàn bộ tiền.
- Hoàn một phần tiền.
- Hoàn tiền nhiều lần cho cùng đơn.
- Hoàn tiền thất bại.
- Hoàn tiền đang chờ xử lý.
- Hoàn tiền sau khi đã quyết toán.
- Hoàn tiền sau khi cửa hàng đã rút tiền.

## 9.4. Voucher và chi phí

- Đơn không sử dụng voucher.
- Đơn chỉ sử dụng voucher cửa hàng.
- Đơn chỉ sử dụng voucher sàn.
- Đơn sử dụng cả hai loại voucher.
- Đơn có miễn phí vận chuyển.
- Đơn có phí hoàn hàng.
- Đơn có hoa hồng Affiliate.
- Đơn bị hoàn hoặc điều chỉnh voucher.
- Đơn bị điều chỉnh phí sàn.
- Đơn bị thu hồi hoa hồng.

## 9.5. Giao dịch qua nhiều kỳ báo cáo

Ví dụ:

- Khách thanh toán ngày 28/12.
- Giao hàng thành công ngày 30/12.
- Quyết toán ngày 06/01 năm sau.
- Cửa hàng nhận tiền ngày 08/01.

Kết quả hiển thị phải đảm bảo:

- Tiền khách thanh toán thuộc tháng 12.
- Tiền chờ quyết toán được phản ánh tại cuối tháng 12.
- Tiền quyết toán và phí sàn đã quyết toán thuộc tháng 1.
- Tiền chuyển khoản cho cửa hàng thuộc tháng 1.
- Không tính lại tiền khách thanh toán vào tháng 1.
- Không làm mất số dư chuyển tiếp giữa hai kỳ.

Kiểm tra tương tự đối với COD, hoàn tiền, đối soát GHN và công nợ.

---

# 10. Yêu cầu kỹ thuật Backend

- Tách riêng các truy vấn báo cáo tài chính Admin khỏi service nghiệp vụ giao dịch.
- Sử dụng các truy vấn chỉ đọc.
- Ưu tiên AsNoTracking đối với Entity Framework Core.
- Tổng hợp số liệu trực tiếp tại database khi phù hợp.
- Không tải toàn bộ đơn hàng và giao dịch vào bộ nhớ chỉ để tính tổng.
- Tránh N+1 Query.
- Không cộng trùng dữ liệu do JOIN giữa đơn hàng, sản phẩm, voucher và giao dịch.
- Xác định đúng cấp độ dữ liệu: đơn hàng, đơn cửa hàng, chi tiết sản phẩm hoặc giao dịch.
- Một giao dịch thanh toán cho nhiều cửa hàng chỉ được tính một lần trong tổng tiền khách thanh toán.
- Sử dụng decimal hoặc kiểu dữ liệu tiền tệ hiện có, không dùng float hoặc double để tính tiền.
- Không tự ý làm tròn sai lệch giá trị giao dịch.
- Có phân trang phía server cho các bảng chi tiết.
- Kiểm tra quyền truy cập Admin đối với toàn bộ API tài chính.
- Không làm lộ dữ liệu tài chính cho người dùng không có quyền.
- Không thay đổi contract API đang được Buyer hoặc Seller sử dụng.
- Nếu cần API mới, tạo API đọc dành riêng cho Admin.
- Không gọi các phương thức cộng ví, trừ ví, quyết toán hoặc xử lý thanh toán từ API báo cáo.
- Không tạo giao dịch mới trong quá trình đọc dữ liệu.

Nếu phát hiện hệ thống chưa có dữ liệu cần thiết để tính một chỉ tiêu, phải ghi rõ nguồn dữ liệu còn thiếu. Không tự ý bổ sung nghiệp vụ ghi nhận giao dịch hoặc thay đổi database.

---

# 11. Xuất báo cáo tài chính

Bổ sung chức năng xuất Excel theo kỳ báo cáo nếu chưa có.

Các sheet đề xuất:

1. Tổng quan tài chính.
2. Thanh toán đơn hàng.
3. Doanh thu và chi phí sàn.
4. Đối soát GHN.
5. Tài chính cửa hàng.
6. Hoàn tiền và công nợ.
7. Dòng tiền thực tế nếu đủ dữ liệu.

Báo cáo phải có:

- Tên báo cáo.
- Khoảng thời gian thống kê.
- Thời điểm xuất báo cáo.
- Đơn vị tiền tệ VND.
- Tổng số liệu.
- Dữ liệu chi tiết.
- Ghi chú cách ghi nhận số liệu.
- Số dư đầu kỳ và cuối kỳ đối với công nợ.
- Ghi chú những chỉ tiêu chưa đủ dữ liệu.

Số liệu trong file Excel phải đồng nhất với số liệu hiển thị trên Admin khi sử dụng cùng bộ lọc và cùng thời điểm dữ liệu.

---

# 12. Nguyên tắc đảm bảo tính chính xác

Bắt buộc đảm bảo:

- Tổng tiền khách thanh toán = Online + COD.
- Tiền thanh toán sau hoàn tiền = Tổng tiền khách thanh toán - Tiền đã hoàn.
- Tổng chi phí sàn bằng tổng các khoản chi phí thuộc trách nhiệm của sàn đã được ghi nhận, sau điều chỉnh nếu có.
- Không tính voucher cửa hàng vào chi phí sàn.
- Không trừ voucher sàn trực tiếp vào phí sàn.
- Không xem toàn bộ tiền khách thanh toán là doanh thu của sàn.
- Không xem tiền cộng vào ví cửa hàng là tiền thực tế đã chuyển khoản.
- Không xem yêu cầu rút tiền đã duyệt là đã chuyển tiền thành công.
- Không xem đơn COD mới đặt là tiền đã thu.
- Không xem tiền COD đã thu là tiền sàn đã thực nhận.
- Không tính trùng các khoản chi phí hoặc giao dịch.
- Không tính trùng khoản tiền chờ quyết toán và khoản đang bị giữ do tranh chấp.
- Không xóa bỏ lịch sử thanh toán khi đơn hàng bị hủy hoặc hoàn trả.
- Không lấy trạng thái đơn hàng hiện tại để thay thế lịch sử giao dịch tài chính.
- Không hiển thị 0 đối với chỉ tiêu không đủ dữ liệu; phải phân biệt rõ giá trị bằng 0 và chưa có dữ liệu.

---

# 13. Kiểm thử và nghiệm thu

Sau khi hoàn thành:

1. Kiểm tra toàn bộ API tài chính Admin.
2. Đối chiếu số liệu hiển thị với dữ liệu thực tế trong database.
3. Kiểm tra tổng hợp theo ngày, tháng, quý, năm.
4. Kiểm tra số dư đầu kỳ và cuối kỳ.
5. Kiểm tra đơn hàng phát sinh qua nhiều tháng.
6. Kiểm tra các trường hợp hủy, hoàn tiền và tranh chấp.
7. Kiểm tra giao dịch thanh toán và quyết toán không bị tính trùng.
8. Kiểm tra bộ lọc, biểu đồ và xuất báo cáo.
9. Kiểm tra responsive.
10. Kiểm tra quyền truy cập Admin.
11. Chạy build, lint và các bài kiểm thử hiện có.
12. Kiểm tra Git diff để đảm bảo không có thay đổi ngoài phạm vi cho phép.

Không sử dụng dữ liệu production để thử nghiệm các thao tác làm thay đổi đơn hàng hoặc dòng tiền.

Không chạy migration, không cập nhật dữ liệu tài chính cũ và không thực hiện giao dịch thử trên môi trường production.

# 14. Báo cáo kết quả sau khi thực hiện

Sau khi hoàn thành, cung cấp báo cáo gồm:

- Các file đã chỉnh sửa.
- Các API Admin đã bổ sung hoặc cập nhật.
- Các chỉ tiêu tài chính đã hoàn thiện.
- Nguồn dữ liệu thực tế của từng chỉ tiêu.
- Công thức và thời điểm ghi nhận từng chỉ tiêu.
- Các trường hợp đã kiểm thử.
- Kết quả kiểm thử.
- Các chỉ tiêu chưa đủ dữ liệu để thống kê.
- Các vấn đề nghiệp vụ hiện tại được phát hiện nhưng chưa chỉnh sửa.
- Những giới hạn còn tồn tại.

Xác nhận dựa trên kết quả kiểm tra thực tế rằng:

- Không thay đổi logic đặt hàng.
- Không thay đổi logic thanh toán.
- Không thay đổi logic giao hàng.
- Không thay đổi logic hủy và hoàn tiền.
- Không thay đổi logic ví người dùng.
- Không thay đổi logic ví cửa hàng.
- Không thay đổi logic quyết toán 7 ngày.
- Không thay đổi logic rút tiền.
- Không thay đổi dòng tiền hiện tại của hệ thống.

**YÊU CẦU CUỐI CÙNG: Chỉ hoàn thiện việc truy vấn, thống kê, tổng hợp, đối soát trên báo cáo và hiển thị tài chính bên Admin. Toàn bộ nghiệp vụ vận hành và dòng tiền hiện tại của Buyer, Seller và hệ thống phải được giữ nguyên. Nếu phát hiện vấn đề cần thay đổi nghiệp vụ, báo cáo lại để được phê duyệt trước khi thực hiện.**