# RÀ SOÁT VÀ HOÀN THIỆN NGHIỆP VỤ GIAO HÀNG, DÒNG TIỀN VÀ QUẢN LÝ TÀI CHÍNH – BÁO CHÍ ONLINE BCA

## 1. Mục tiêu

Hãy kiểm tra toàn bộ source code hiện tại của dự án, bao gồm Backend, Frontend người mua, Seller, Admin, Database, API, Background Jobs, Webhook thanh toán và tích hợp GHN.

Mục tiêu là chuẩn hóa toàn bộ quy trình từ khi khách đặt hàng, thanh toán, giao hàng, chuyển hoàn, trả hàng, khiếu nại, hoàn tiền, quyết toán cho cửa hàng đến khi cửa hàng rút tiền.

Đồng thời, thiết kế và chỉnh sửa lại toàn bộ module Quản lý tài chính của Admin theo hướng đơn giản, trực quan, dễ hiểu, dễ quản lý và phản ánh chính xác dòng tiền thực tế.

Không chỉ phân tích hoặc đưa ra đề xuất. Sau khi kiểm tra, phải trực tiếp sửa các phần chưa đúng nghiệp vụ trong source code.

## 2. Nguyên tắc nghiệp vụ bắt buộc

Hệ thống hoạt động theo mô hình Marketplace, trong đó sàn quản lý toàn bộ dòng tiền thanh toán đơn hàng.

- Khách thanh toán online: tiền được chuyển về tài khoản của sàn.
- Khách thanh toán COD: GHN thu hộ tiền từ khách hàng.
- GHN chuyển toàn bộ tiền COD đã thu về tài khoản sàn theo kỳ đối soát.
- Sàn thanh toán phí vận chuyển cho GHN theo kỳ riêng.
- Không mặc định cấn trừ phí vận chuyển vào tiền COD.
- Sàn chịu phí giao hàng thông thường theo chính sách miễn phí vận chuyển hiện tại.
- Cửa hàng không trực tiếp nhận tiền thanh toán từ khách hoặc GHN.
- Áp dụng chính sách bảo vệ người mua 7 ngày (168 giờ), tính từ thời điểm GHN xác nhận giao hàng thành công.
- Sau 7 ngày, nếu đơn hàng đủ điều kiện, hệ thống tự động quyết toán và cộng tiền vào ví khả dụng của cửa hàng.
- Đối với COD, dù GHN chưa chuyển tiền về sàn, hệ thống vẫn phải tự động quyết toán cho cửa hàng sau 7 ngày.
- Không được lấy trạng thái đối soát COD làm điều kiện bắt buộc để cộng tiền vào ví cửa hàng.
- Nếu có khiếu nại, trả hàng hoặc tranh chấp đang xử lý thì tiếp tục giữ tiền, kể cả đã quá 7 ngày.
- Cộng tiền vào ví cửa hàng là nghiệp vụ quyết toán nội bộ, không phải giao dịch chuyển tiền thực tế.
- Chỉ ghi nhận tiền thực chi khi sàn thực sự chuyển khoản thành công cho cửa hàng hoặc các bên liên quan.

Giữ nguyên các cấu hình hiện tại của hệ thống, bao gồm phí sàn 12%, thời hạn shop phản hồi 24 giờ, giới hạn rút tiền và các chính sách khác đang được áp dụng. Không hardcode nếu hệ thống đã có cấu hình trong Database.

## 3. TASK 1 – Kiểm tra toàn bộ hệ thống hiện tại

Trước khi sửa, hãy kiểm tra:

- Các bảng liên quan đến Orders, OrderItems, Payments, Shipments, Wallets, Transactions, Settlements, Refunds, Returns, Complaints, Withdrawals và đối soát vận chuyển.
- Các Entity, Enum, Service, Repository, Controller và API liên quan.
- Quy trình cập nhật trạng thái đơn hàng.
- Quy trình xử lý webhook từ GHN.
- Quy trình xử lý callback/webhook thanh toán online.
- Background Job tự động hoàn thành đơn hàng và quyết toán sau 7 ngày.
- Quy trình cộng, trừ và giữ số dư ví cửa hàng.
- Quy trình rút tiền và xác nhận chuyển khoản.
- Quy trình hoàn tiền toàn bộ và hoàn tiền một phần.
- Quy trình xử lý khiếu nại và trả hàng.
- Công thức thống kê tài chính hiện tại.
- Các trang tài chính Admin, Seller và lịch sử giao dịch của người dùng.

Xác định rõ:

- Những nghiệp vụ đã đúng.
- Những nghiệp vụ đang sai.
- Những nghiệp vụ còn thiếu.
- Những bảng hoặc trường dữ liệu bị trùng lặp.
- Những trạng thái đang bị sử dụng sai mục đích.
- Những chỉ số tài chính đang tính sai hoặc không đồng nhất.
- Những nguy cơ cộng tiền hai lần, hoàn tiền hai lần hoặc thất thoát tiền.

Ưu tiên tận dụng cấu trúc hiện có. Không tự ý tạo thêm nhiều bảng nếu các bảng hiện tại có thể đáp ứng nghiệp vụ.

## 4. TASK 2 – Chuẩn hóa quy trình thanh toán online

### 4.1. Giao hàng thành công

Quy trình:

1. Khách đặt hàng.
2. Khách thanh toán online thành công.
3. Hệ thống xác nhận thanh toán thông qua webhook hoặc API xác minh đáng tin cậy.
4. Shop xác nhận và chuẩn bị hàng.
5. GHN lấy hàng và vận chuyển.
6. GHN xác nhận giao hàng thành công.
7. Bắt đầu thời hạn bảo vệ người mua 168 giờ.
8. Hết thời hạn bảo vệ, không có khiếu nại hoặc trả hàng đang xử lý.
9. Hệ thống tự động hoàn thành đơn hàng và quyết toán.
10. Khấu trừ phí sàn và các khoản phí shop phải chịu nếu có.
11. Cộng số tiền được hưởng vào ví khả dụng của shop.
12. Shop có thể gửi yêu cầu rút tiền.

Phải phân biệt thanh toán thành công của khách và tiền thực tế đã về tài khoản ngân hàng của sàn.

### 4.2. Khách hủy đơn trước khi giao hàng

- Nếu khách đã thanh toán thì tạo yêu cầu hoàn tiền.
- Không quyết toán cho shop.
- Không ghi nhận doanh thu phí sàn từ đơn bị hủy.
- Không ghi nhận phí vận chuyển nếu chưa thực sự phát sinh.
- Chỉ cập nhật trạng thái đã hoàn tiền khi giao dịch hoàn tiền thực sự thành công.

### 4.3. Khách không nhận hàng

- GHN cập nhật trạng thái giao hàng thất bại.
- Thực hiện chuyển hoàn hàng về shop.
- Theo dõi phí giao đi, phí chuyển hoàn và phụ phí thực tế.
- Xác định trách nhiệm chịu phí dựa trên nguyên nhân.
- Xử lý hoàn tiền cho khách theo kết quả nghiệp vụ và chính sách áp dụng.
- Không quyết toán cho shop đối với giá trị hàng hóa không bán thành công.
- Không ghi nhận doanh thu phí sàn đối với phần hàng hóa bị hủy hoặc hoàn toàn bộ.

## 5. TASK 3 – Chuẩn hóa quy trình thanh toán COD

### 5.1. Giao hàng thành công

Quy trình:

1. Khách đặt đơn COD.
2. Trạng thái thanh toán ban đầu là chưa thanh toán.
3. Shop xác nhận và giao hàng cho GHN.
4. GHN giao hàng thành công và xác nhận đã thu tiền từ khách.
5. Ghi nhận khách đã thanh toán COD.
6. Ghi nhận khoản tiền COD phải thu từ GHN.
7. Bắt đầu thời gian bảo vệ người mua 168 giờ.
8. Hết 168 giờ, nếu không có tranh chấp hoặc trả hàng đang xử lý thì tự động quyết toán cho shop.
9. Cộng tiền vào ví khả dụng của shop, bất kể GHN đã chuyển tiền về sàn hay chưa.
10. GHN chuyển tiền COD về sàn theo kỳ đối soát.
11. Khi xác nhận tiền thực tế đã về ngân hàng, ghi nhận tiền thực nhận và giảm khoản phải thu GHN.

**Yêu cầu đặc biệt quan trọng:**

Không được chặn quyết toán shop vì COD chưa về sàn.

Ví dụ:

- Giá trị đơn hàng: 500.000đ.
- Phí sàn: 12%, tương ứng 60.000đ.
- Tiền shop được nhận: 440.000đ.
- Phí vận chuyển do sàn chịu: 30.000đ.

Ngày 01/12: GHN giao thành công và thu 500.000đ.

Ngày 08/12: Hết 7 ngày bảo vệ, không có khiếu nại.

Hệ thống phải tự động cộng 440.000đ vào ví khả dụng của shop, dù sàn chưa nhận 500.000đ từ GHN.

Ngày 10/12: GHN chuyển 500.000đ về sàn.

Hệ thống chỉ ghi nhận tiền thực nhận và giảm khoản phải thu GHN. Tuyệt đối không cộng lại tiền vào ví shop lần thứ hai.

### 5.2. Khách không nhận hàng COD

- Khách chưa thanh toán.
- GHN chưa thu tiền.
- Không ghi nhận doanh thu bán hàng thành công.
- Không ghi nhận khoản phải thu COD từ GHN.
- Không tạo giao dịch thực thu COD.
- Không cộng tiền vào ví shop.
- Không phát sinh hoàn tiền cho khách nếu khách chưa thanh toán.
- Theo dõi phí giao hàng thất bại và phí chuyển hoàn thực tế.
- Xác định bên chịu phí theo nguyên nhân và chính sách.

Phải phân biệt số tiền COD dự kiến cần thu và số tiền COD GHN thực tế đã thu.

Không tạo các giao dịch tài chính có giá trị 0đ nếu không có nghiệp vụ tài chính thực sự phát sinh.

## 6. TASK 4 – Chuẩn hóa chính sách bảo vệ người mua 7 ngày

Kiểm tra và sửa Background Job tự động hoàn thành đơn hàng, quyết toán và cộng tiền vào ví shop.

Điều kiện quyết toán:

- Đơn hàng đã giao thành công.
- Có thời điểm giao hàng thành công hợp lệ.
- Đã hết 168 giờ kể từ thời điểm giao hàng thành công.
- Khách đã thanh toán online thành công hoặc GHN xác nhận đã thu đủ COD.
- Không còn khiếu nại đang xử lý.
- Không còn yêu cầu trả hàng đang xử lý.
- Đã xác định đầy đủ các khoản hoàn tiền và nghĩa vụ tài chính liên quan.
- Các khoản tiền phải hoàn đã được xử lý theo quy trình, không được giải phóng phần tiền đang dành để hoàn khách.
- Đơn hàng chưa được quyết toán trước đó.

Không kiểm tra điều kiện GHN đã chuyển COD về sàn hay chưa.

Nếu khách khiếu nại vào ngày thứ 6 và khiếu nại được xử lý vào ngày thứ 12 thì phải tiếp tục giữ tiền đến ngày thứ 12.

Sau khi xử lý xong:

- Nếu khiếu nại không hợp lệ: quyết toán theo giá trị đơn hàng đủ điều kiện.
- Nếu hoàn tiền một phần: quyết toán phần giá trị còn lại.
- Nếu hoàn tiền toàn bộ: không cộng doanh thu đơn hàng vào ví shop.
- Nếu trả hàng đang vận chuyển: tiếp tục giữ tiền.

Không bắt đầu lại 7 ngày chỉ vì khiếu nại được đóng, trừ trường hợp đổi hàng hoặc giao bổ sung có chính sách bảo vệ mới được quy định rõ.

Background Job phải có khả năng chạy lại an toàn, xử lý các đơn hàng bị bỏ sót khi hệ thống restart và không cộng tiền trùng lặp.

## 7. TASK 5 – Chuẩn hóa quy trình trả hàng và chuyển hoàn

Phải phân biệt hai nghiệp vụ:

### Chuyển hoàn

Áp dụng khi khách chưa nhận hàng, giao hàng thất bại hoặc khách từ chối nhận hàng. GHN chuyển hàng về shop.

### Trả hàng

Áp dụng khi khách đã nhận hàng và gửi yêu cầu trả hàng trong thời gian bảo vệ người mua.

Quy trình trả hàng:

1. Khách gửi yêu cầu trả hàng, lý do và bằng chứng.
2. Hệ thống kiểm tra thời hạn bảo vệ.
3. Tạm khóa quyết toán đơn hàng.
4. Shop phản hồi trong 24 giờ.
5. Shop đồng ý, từ chối hoặc không phản hồi.
6. Nếu shop từ chối hoặc quá hạn phản hồi, chuyển Admin xử lý.
7. Khi yêu cầu được chấp thuận, tạo hoặc ghi nhận vận đơn trả hàng.
8. Khách gửi trả hàng.
9. Shop nhận và kiểm tra hàng trả.
10. Xác nhận kết quả trả hàng hoặc chuyển Admin xử lý nếu phát sinh tranh chấp.
11. Xác định số tiền hoàn khách và trách nhiệm chịu phí.
12. Thực hiện hoàn tiền.
13. Quyết toán phần giá trị còn lại nếu có.

Hỗ trợ:

- Trả hàng toàn bộ.
- Trả hàng một phần.
- Trả một sản phẩm trong đơn có nhiều sản phẩm.
- Trả một phần số lượng của cùng một sản phẩm.
- Hoàn tiền toàn bộ không cần trả hàng.
- Hoàn tiền một phần không cần trả hàng.

Không đánh dấu toàn bộ đơn hàng là đã trả hàng nếu khách chỉ trả một phần sản phẩm.

Các khoản voucher, giảm giá, trợ giá, phí sàn và hoa hồng Affiliate phải được điều chỉnh theo giá trị hàng hóa thực tế còn lại.

## 8. TASK 6 – Chuẩn hóa nghiệp vụ khiếu nại

Áp dụng cho cả thanh toán online và COD.

Khi khách gửi khiếu nại hợp lệ trong 7 ngày:

- Tạm khóa quyết toán.
- Ghi nhận thời điểm khiếu nại.
- Lưu bằng chứng và lịch sử xử lý.
- Thông báo cho shop.
- Shop phản hồi trong thời hạn quy định.
- Admin xử lý nếu hai bên không thống nhất hoặc shop quá hạn phản hồi.

Các kết quả xử lý cần hỗ trợ:

- Từ chối khiếu nại.
- Chấp thuận hoàn tiền toàn bộ.
- Chấp thuận hoàn tiền một phần.
- Chấp thuận trả hàng và hoàn tiền.
- Đổi hàng hoặc giao bổ sung.
- Xác định lỗi thuộc shop.
- Xác định lỗi thuộc khách.
- Xác định lỗi thuộc GHN.
- Xác định trách nhiệm thuộc sàn.

Kết quả xử lý khiếu nại phải tự động đồng bộ sang nghiệp vụ hoàn tiền, quyết toán và phân bổ chi phí.

Không yêu cầu Admin nhập lại cùng một kết quả tại nhiều module.

Đối với khiếu nại sau 7 ngày, cần hỗ trợ quy trình ngoại lệ hoặc bảo hành theo chính sách và quy định áp dụng. Không tự ý thu hồi số dư shop nếu chưa có căn cứ nghiệp vụ.

## 9. TASK 7 – Chuẩn hóa phí vận chuyển và trách nhiệm chịu phí

Phân biệt rõ:

- Phí giao hàng thông thường.
- Phí giao hàng thất bại.
- Phí chuyển hoàn.
- Phí trả hàng sau khi khách đã nhận.
- Phí giao lại.
- Phụ phí vận chuyển.
- Các khoản điều chỉnh phí.
- Các khoản bồi thường từ GHN.

Mỗi khoản phí cần xác định:

- Đơn hàng và vận đơn liên quan.
- Loại phí.
- Số tiền dự kiến.
- Số tiền thực tế đã xác nhận.
- Bên chịu phí.
- Lý do chịu phí.
- Trạng thái xác nhận phí.
- Trạng thái thanh toán phí.
- Kỳ đối soát.
- Chứng từ liên quan.

Nguyên tắc:

- Giao hàng thành công thông thường: sàn chịu phí.
- Các trường hợp lỗi shop, lỗi khách hoặc lỗi GHN: phân bổ theo chính sách đã được xác nhận và kết quả xử lý.
- Không mặc định shop phải chịu tất cả phí hoàn hàng.
- Nếu chưa xác định được trách nhiệm, giữ trạng thái chờ xác định.
- Không tự động khấu trừ tiền khách hoặc shop khi chưa có căn cứ.
- Nếu shop phải chịu phí thì khấu trừ theo chính sách hợp lệ.
- Nếu số dư shop không đủ thì ghi nhận khoản công nợ phải thu từ shop.
- Không tạo yêu cầu rút tiền âm.
- Không khấu trừ trùng lặp cùng một khoản phí.

Sàn vẫn phải thanh toán các khoản phí GHN đã xác nhận theo kỳ, độc lập với việc thu hồi phí từ shop hoặc khách.

Các chính sách chịu phí chưa được quy định rõ phải được liệt kê để xác nhận, không tự ý hardcode.

## 10. TASK 8 – Chuẩn hóa quy trình hoàn tiền

### Thanh toán online

Ưu tiên hoàn tiền qua phương thức thanh toán ban đầu nếu được hỗ trợ. Nếu không hỗ trợ, sử dụng quy trình chuyển khoản đã được xác minh.

### Thanh toán COD

Sàn hoàn tiền cho khách thông qua tài khoản ngân hàng hưởng thụ đã được xác minh hoặc phương thức hoàn tiền hợp lệ của hệ thống.

Nếu GHN đã thu COD nhưng chưa chuyển về sàn:

- Sàn vẫn phải xử lý hoàn tiền theo thời hạn đã cam kết.
- Có thể sử dụng nguồn tiền dự phòng để hoàn khách trước.
- Tiếp tục theo dõi khoản COD phải thu từ GHN.
- Không xóa công nợ GHN khi hoàn tiền cho khách.

Phải phân biệt:

- Số tiền được duyệt hoàn.
- Số tiền đang chờ hoàn.
- Số tiền đã hoàn thành công.
- Số tiền hoàn thất bại.

Không đánh dấu hoàn tiền thành công chỉ vì Admin đã duyệt.

Không cho phép tổng số tiền hoàn vượt quá số tiền khách thực tế đã thanh toán và đủ điều kiện hoàn.

Hỗ trợ hoàn tiền nhiều lần đối với một đơn hàng nhưng không được hoàn trùng lặp.

## 11. TASK 9 – Chuẩn hóa đối soát GHN

Tách thành hai luồng độc lập.

### 11.1. Đối soát COD

Theo dõi:

- COD còn phải thu đầu kỳ.
- COD GHN đã thu từ khách trong kỳ.
- COD GHN đã chuyển về sàn trong kỳ.
- COD còn phải thu cuối kỳ.
- Khoản chênh lệch cần xử lý.
- COD quá hạn thanh toán.
- Danh sách vận đơn thuộc kỳ đối soát.
- Mã giao dịch ngân hàng.
- Chứng từ nhận tiền.

Công thức:

COD còn phải thu cuối kỳ = COD còn phải thu đầu kỳ + COD thực tế GHN thu trong kỳ − COD thực tế đã chuyển về sàn trong kỳ ± Điều chỉnh hợp lệ.

Phải hỗ trợ GHN chuyển tiền theo lô, nhiều vận đơn trong một giao dịch ngân hàng và nhận tiền một phần.

Khi xác nhận nhận COD:

- Ghi nhận giao dịch tiền vào.
- Giảm khoản phải thu GHN.
- Cập nhật trạng thái đối soát.
- Không cộng lại tiền vào ví shop.
- Không ghi nhận lại doanh thu phí sàn.

### 11.2. Đối soát phí vận chuyển

Theo dõi:

- Phí chưa thanh toán đầu kỳ.
- Phí thực tế đã xác nhận trong kỳ.
- Phí sàn đã thanh toán GHN trong kỳ.
- Phí còn phải thanh toán cuối kỳ.
- Phí dự kiến chưa được xác nhận.
- Danh sách vận đơn và chi tiết từng loại phí.
- Chứng từ thanh toán.

Công thức:

Phí còn phải trả cuối kỳ = Phí còn phải trả đầu kỳ + Phí đã xác nhận trong kỳ − Phí đã thanh toán trong kỳ ± Điều chỉnh hợp lệ.

Không đưa phí dự kiến chưa xác nhận vào tổng phí thực tế phải trả.

### 11.3. Bồi thường vận chuyển

Quản lý riêng:

- Hồ sơ yêu cầu bồi thường.
- Số tiền yêu cầu.
- Số tiền GHN chấp thuận.
- Số tiền đã nhận.
- Số tiền chưa nhận.
- Bên được hưởng khoản bồi thường.
- Chứng từ và kết quả xử lý.

Không mặc định toàn bộ tiền bồi thường là doanh thu của sàn.

Kiểm tra API GHN hiện tại để xác định dữ liệu nào có thể tự động đồng bộ và dữ liệu nào cần Admin xác nhận thủ công.

Không giả lập API GHN hoặc tự động xác nhận đã nhận tiền khi không có dữ liệu thực tế.

## 12. TASK 10 – Chuẩn hóa ví cửa hàng và yêu cầu rút tiền

Phân biệt các khoản:

- Tiền chờ quyết toán: đơn đã giao nhưng chưa hết 7 ngày.
- Tiền tạm giữ: đơn đang khiếu nại hoặc trả hàng.
- Số dư khả dụng: tiền đã quyết toán và được phép yêu cầu rút.
- Tiền đang yêu cầu rút: số tiền đã được giữ cho yêu cầu rút.
- Tổng tiền đã rút thành công.
- Công nợ shop phải trả sàn.

Quy trình rút tiền:

1. Shop nhập số tiền cần rút.
2. Kiểm tra số dư khả dụng và giới hạn rút tiền.
3. Chọn tài khoản ngân hàng hưởng thụ đã lưu.
4. Tạo yêu cầu rút và giữ số tiền tương ứng.
5. Admin kiểm tra và duyệt.
6. Admin thực hiện chuyển khoản.
7. Xác nhận giao dịch chuyển khoản thành công.
8. Ghi nhận tiền thực chi và hoàn tất yêu cầu.

Nếu yêu cầu bị từ chối hoặc hủy hợp lệ thì giải phóng khoản tiền đang giữ về số dư khả dụng.

Nếu chuyển khoản thất bại hoặc chưa rõ kết quả, phải xác minh giao dịch trước khi giải phóng số dư hoặc thực hiện chuyển khoản lại.

Không cho phép số dư khả dụng âm.

Việc GHN chưa chuyển COD không được dùng để ngăn shop gửi yêu cầu rút tiền từ số dư khả dụng.

Sàn cần theo dõi khả năng thanh khoản và cảnh báo thiếu nguồn tiền chi trả, không được tự ý sửa số dư hoặc đánh dấu đã chi trả khi chưa chuyển tiền.

## 13. TASK 11 – Chuẩn hóa các nhóm trạng thái

Không sử dụng một trạng thái duy nhất cho toàn bộ đơn hàng và nghiệp vụ tài chính.

Kiểm tra các Enum hiện có và chuẩn hóa theo các nhóm sau:

| Nhóm | Trách nhiệm |
|---|---|
| OrderStatus | Vòng đời đơn hàng |
| ShippingStatus | Trạng thái vận chuyển |
| PaymentStatus | Trạng thái khách thanh toán |
| CollectionStatus | Trạng thái sàn thực nhận tiền |
| SettlementStatus | Trạng thái quyết toán shop |
| ReturnStatus | Trạng thái trả hàng |
| RefundStatus | Trạng thái hoàn tiền |
| DisputeStatus | Trạng thái khiếu nại |
| WithdrawalStatus | Trạng thái rút tiền |
| ReconciliationStatus | Trạng thái đối soát |
| ShippingFeeStatus | Trạng thái xác nhận và thanh toán phí vận chuyển |

Đây là các nhóm nghiệp vụ cần phân biệt, không bắt buộc tạo thêm trường hoặc bảng nếu cấu trúc hiện tại đã đáp ứng.

Đối với trạng thái quyết toán, cần thể hiện được:

- Chưa đủ điều kiện.
- Đang giữ tiền 7 ngày.
- Tạm giữ do khiếu nại hoặc trả hàng.
- Đủ điều kiện quyết toán.
- Đã quyết toán.
- Không quyết toán.

Đối với trạng thái thực nhận tiền:

- Chưa phát sinh thu tiền.
- Chờ chuyển tiền về sàn.
- Đã nhận một phần.
- Đã nhận đủ.
- Có chênh lệch cần xử lý.

Một đơn COD có thể đồng thời:

- Đơn hàng: Hoàn thành.
- Thanh toán: Đã thanh toán.
- Vận chuyển: Giao thành công.
- Quyết toán: Đã quyết toán.
- Tiền thực nhận: Chờ GHN chuyển COD.

Đây là trạng thái hợp lệ, không phải lỗi.

Lưu trạng thái gốc từ GHN và trạng thái đã chuẩn hóa của hệ thống để phục vụ đối soát.

## 14. TASK 12 – Kiểm tra và chuẩn hóa cách tính dòng tiền

Phải phân biệt rõ ba nhóm dữ liệu:

### A. Giá trị giao dịch của khách hàng

- Tổng tiền khách đã thanh toán.
- Tổng thanh toán online thành công.
- Tổng COD thực tế đã thu từ khách.
- Tổng tiền đã hoàn cho khách.

### B. Dòng tiền thực tế của sàn

Tiền vào:

- Tiền thanh toán online thực tế đã nhận.
- Tiền COD thực tế GHN đã chuyển.
- Tiền bồi thường thực tế đã nhận.
- Tiền quảng cáo và các khoản thu khác thực tế đã nhận nếu có.

Tiền ra:

- Tiền đã chuyển khoản cho shop.
- Tiền đã thanh toán GHN.
- Tiền đã hoàn cho khách.
- Tiền đã chi trả Affiliate.
- Các khoản chi thực tế khác.

Chênh lệch dòng tiền trong kỳ = Tổng tiền thực nhận trong kỳ − Tổng tiền thực chi trong kỳ.

Không gọi chênh lệch dòng tiền trong kỳ là số dư ngân hàng hiện tại nếu chưa tính số dư đầu kỳ và các khoản điều chỉnh.

### C. Doanh thu, chi phí và nghĩa vụ tài chính

- Doanh thu phí sàn.
- Doanh thu quảng cáo nếu có.
- Các khoản doanh thu khác.
- Chi phí vận chuyển do sàn chịu.
- Chi phí trợ giá voucher.
- Chi phí Affiliate.
- Các khoản chi phí khác.
- Tiền phải trả shop.
- Tiền phải thu GHN.
- Phí phải trả GHN.
- Tiền phải hoàn khách.
- Công nợ shop.

Không được xem toàn bộ tiền khách thanh toán là doanh thu của sàn.

Không được xem việc cộng tiền vào ví shop là tiền thực chi.

Không được xem phí vận chuyển dự kiến là phí đã thanh toán.

Không được xem COD GHN đã thu là tiền sàn đã thực nhận.

Các khoản trợ giá, hoàn tiền, Affiliate và phí phải được tính đúng bản chất, tránh ghi nhận hai lần.

## 15. TASK 13 – Thiết kế lại toàn bộ module Quản lý tài chính Admin

Giao diện hiện tại có quá nhiều thông số, thuật ngữ khó hiểu và các tab có chức năng chồng chéo.

Hãy thiết kế lại theo hướng dễ hiểu, dễ quản lý, giữ nguyên màu đỏ chủ đạo và phong cách thiết kế chung của Admin Báo chí Online BCA.

Đề xuất cấu trúc:

1. Tổng quan.
2. Thu chi.
3. Quyết toán đơn hàng.
4. Đối soát vận chuyển.
5. Số dư cửa hàng.
6. Yêu cầu rút tiền.
7. Hoàn tiền.
8. Cấu hình.

Có thể bỏ tab Công nợ riêng nếu toàn bộ chức năng quản lý công nợ đã được chuyển đầy đủ vào Số dư cửa hàng và Đối soát vận chuyển.

Không được xóa dữ liệu hoặc làm mất chức năng quản lý hiện có khi tổ chức lại giao diện.

### 15.1. Trang Tổng quan tài chính

Chia thành các nhóm rõ ràng.

**Nhóm 1 – Tổng tiền khách thanh toán**

- Tổng tiền khách thanh toán.
- Thanh toán online.
- COD đã thu từ khách.

**Nhóm 2 – Dòng tiền thực tế**

- Tổng tiền sàn đã nhận.
- Tổng tiền sàn đã chi.
- Chênh lệch thu chi trong kỳ.

Có phần chi tiết tiền đã nhận và tiền đã chi.

**Nhóm 3 – Các khoản chưa nhận và chưa chi trả**

Tiền chưa nhận:

- COD chờ GHN chuyển về.
- Thanh toán online chờ chuyển về.
- Các khoản phải thu khác.

Tiền chưa chi trả:

- Tiền đã quyết toán còn phải trả shop.
- Phí GHN chưa thanh toán.
- Tiền khách đang chờ hoàn.
- Hoa hồng Affiliate phải trả nếu có.

**Nhóm 4 – Quyết toán cửa hàng**

- Tiền đang chờ hết 7 ngày.
- Tiền đang giữ do khiếu nại.
- Tiền đã quyết toán trong kỳ.
- Tiền đã quyết toán nhưng COD chưa về.
- Tổng số dư shop khả dụng.
- Tiền shop đang yêu cầu rút.
- Tiền sàn đã ứng trả shop khi COD chưa về, nếu hệ thống có đủ dữ liệu phân bổ để xác định chính xác.

Không cộng trùng số dư khả dụng và tiền đang yêu cầu rút vào tổng nghĩa vụ phải trả.

**Nhóm 5 – Doanh thu và chi phí sàn**

- Doanh thu phí sàn.
- Doanh thu quảng cáo nếu có.
- Tổng doanh thu sàn.
- Chi phí vận chuyển sàn chịu.
- Chi phí Affiliate.
- Chi phí trợ giá.
- Tổng chi phí sàn được ghi nhận.
- Chênh lệch doanh thu và chi phí được ghi nhận.

Không gọi đây là lợi nhuận ròng nếu hệ thống chưa quản lý đầy đủ thuế và các chi phí vận hành.

**Nhóm 6 – Giao dịch thu chi gần đây**

Hiển thị bảng giao dịch thực tế gần nhất.

Không đưa tất cả các loại phụ phí, bồi thường và thuật ngữ kế toán chi tiết lên trang tổng quan. Chuyển các thông tin này xuống trang nghiệp vụ tương ứng.

### 15.2. Trang Thu chi

Đổi tên tab Giao dịch thành Thu chi.

Trang này chỉ quản lý các giao dịch tiền thực tế vào và ra khỏi sàn.

Các chỉ số:

- Tổng tiền thu.
- Tổng tiền chi.
- Chênh lệch thu chi.

Các bộ lọc:

- Tất cả.
- Tiền vào.
- Tiền ra.
- Loại giao dịch.
- Khoảng thời gian.
- Phương thức thanh toán.
- Mã giao dịch hoặc mã tham chiếu.

Bảng hiển thị:

- Mã giao dịch.
- Nội dung.
- Loại thu/chi.
- Đối tượng liên quan.
- Số tiền.
- Mã tham chiếu.
- Thời gian giao dịch.
- Trạng thái.
- Xem chi tiết.

Tiền vào hiển thị dấu cộng và màu xanh.

Tiền ra hiển thị dấu trừ và màu đỏ.

Không đưa các giao dịch cộng số dư nội bộ, giữ tiền hoặc giải phóng số dư vào tổng thu chi thực tế.

Các giao dịch đang chờ xác nhận không được cộng vào tổng tiền thực nhận hoặc thực chi.

### 15.3. Trang Quyết toán đơn hàng

Hiển thị các nhóm:

- Tất cả.
- Đang giữ tiền 7 ngày.
- Tạm giữ do khiếu nại.
- Đủ điều kiện quyết toán.
- Đã quyết toán.
- Không quyết toán.

Thông tin mỗi đơn:

- Mã đơn hàng.
- Tên cửa hàng.
- Phương thức thanh toán.
- Giá trị đơn hàng.
- Số tiền hoàn khách.
- Phí sàn.
- Khoản phí shop chịu.
- Tiền shop được nhận.
- Ngày giao thành công.
- Thời điểm hết bảo vệ.
- Trạng thái quyết toán.

Có thể hiển thị thời gian còn lại trước khi tự động quyết toán.

Khi xem chi tiết phải giải thích rõ cách tính tiền shop được nhận.

Không yêu cầu Admin xác nhận thủ công đối với các đơn đủ điều kiện tự động quyết toán.

### 15.4. Trang Đối soát vận chuyển

Thiết kế lại để Admin dễ hiểu hai vấn đề chính:

- GHN còn giữ bao nhiêu tiền COD của sàn?
- Sàn còn phải thanh toán bao nhiêu tiền phí cho GHN?

Phần đầu hiển thị hai card lớn:

**COD chờ GHN chuyển về**

- Còn phải thu đầu kỳ.
- GHN thu hộ trong kỳ.
- Đã nhận trong kỳ.
- Còn phải thu cuối kỳ.

**Phí vận chuyển còn phải trả GHN**

- Còn phải trả đầu kỳ.
- Phí phát sinh đã xác nhận.
- Đã thanh toán trong kỳ.
- Còn phải trả cuối kỳ.

Các tab con:

- Đối soát COD.
- Đối soát phí vận chuyển.
- Bồi thường.
- Lịch sử đối soát.

Các thao tác ghi nhận tiền phải đặt đúng tab tương ứng.

Hỗ trợ xem danh sách vận đơn theo kỳ, số tiền chênh lệch, chứng từ và giao dịch ngân hàng.

Không bố trí quá nhiều nút chức năng ngang hàng gây rối giao diện.

### 15.5. Trang Số dư cửa hàng

Hiển thị danh sách cửa hàng và các khoản:

- Tiền chờ quyết toán.
- Tiền đang tạm giữ.
- Số dư khả dụng.
- Tiền đang yêu cầu rút.
- Tổng tiền đã rút.
- Công nợ phải trả sàn.

Khi xem chi tiết cửa hàng:

- Thông tin cửa hàng.
- Tổng quan số dư.
- Lịch sử quyết toán.
- Lịch sử biến động ví.
- Lịch sử rút tiền.
- Lịch sử công nợ.
- Các khoản khấu trừ và lý do.

Không cho phép Admin tự ý sửa trực tiếp số dư trong Database thông qua giao diện.

Mọi điều chỉnh hợp lệ phải có giao dịch điều chỉnh, lý do, người thực hiện và lịch sử kiểm toán.

### 15.6. Trang Yêu cầu rút tiền

Hiển thị:

- Tổng số tiền đang chờ xử lý.
- Tổng số tiền đã duyệt.
- Tổng số tiền đã chi trả.
- Các yêu cầu chuyển khoản thất bại.

Danh sách gồm:

- Mã yêu cầu.
- Cửa hàng.
- Số tiền.
- Ngân hàng hưởng thụ.
- Thời gian yêu cầu.
- Trạng thái.
- Thao tác xem chi tiết.

Popup hoặc trang chi tiết cần có thông tin ngân hàng, mã QR nếu được hỗ trợ, số tiền chuyển khoản, nội dung chuyển khoản và chứng từ.

Phân biệt thao tác duyệt yêu cầu với xác nhận đã chuyển khoản.

### 15.7. Trang Hoàn tiền

Hiển thị:

- Tổng tiền chờ hoàn.
- Tổng tiền đang xử lý.
- Tổng tiền đã hoàn thành công.
- Tổng tiền hoàn thất bại.

Danh sách gồm:

- Mã yêu cầu hoàn tiền.
- Mã đơn hàng.
- Khách hàng.
- Cửa hàng.
- Phương thức thanh toán ban đầu.
- Lý do hoàn tiền.
- Số tiền hoàn.
- Thời gian.
- Trạng thái.

Khi xem chi tiết phải có kết quả khiếu nại hoặc trả hàng liên quan, thông tin tài khoản hưởng thụ và lịch sử xử lý.

Không xử lý lại nghiệp vụ khiếu nại tại trang tài chính. Trang tài chính chỉ thực hiện nghĩa vụ hoàn tiền đã được xác định.

### 15.8. Trang Cấu hình tài chính

Chia thành các nhóm:

- Chính sách bảo vệ người mua.
- Thời hạn phản hồi của shop.
- Cấu hình phí sàn.
- Giới hạn rút tiền.
- Chính sách chịu phí vận chuyển.
- Tài khoản ngân hàng nhận COD từ GHN.

Thiết kế gọn gàng, có mô tả từng cấu hình và nút lưu riêng phù hợp.

Không hiển thị bộ lọc thời gian hoặc xuất báo cáo tại tab Cấu hình.

Không đưa cấu hình chương trình Affiliate hoặc Quảng cáo vào trang này nếu hệ thống đã có module quản lý chương trình riêng.

## 16. TASK 14 – Kiểm tra tính chính xác của báo cáo tài chính

Kiểm tra các vấn đề hiện đang xuất hiện trên giao diện:

- Tổng tiền khách thanh toán hiển thị 413.400đ nhưng thanh toán online và COD đã thu đều bằng 0đ.
- Danh sách giao dịch COD có trạng thái Đã chi trả nhưng không rõ bên nào đã chi trả cho bên nào.
- Có giao dịch COD nhưng các chỉ số COD đã thu, COD đã nhận và COD còn phải thu đều bằng 0đ.
- Có giao dịch thu hộ COD giá trị 0đ đang chờ xử lý.

Truy vết nguyên nhân từ Database, Service, API đến Frontend.

Không sửa bằng cách hardcode số liệu hoặc chỉ đổi tên chỉ số.

Yêu cầu:

- Các chỉ số phải lấy từ nguồn dữ liệu thống nhất.
- Các khoản phát sinh trong kỳ phải lọc theo thời điểm phát sinh đúng nghiệp vụ.
- Các khoản số dư và công nợ cuối kỳ phải tính lũy kế đến thời điểm cuối kỳ.
- Không bỏ qua số dư hoặc công nợ đầu kỳ.
- Hỗ trợ lọc ngày, tuần, tháng, quý, năm và khoảng thời gian tùy chọn.
- Sử dụng múi giờ Asia/Ho_Chi_Minh khi xác định kỳ báo cáo.
- Dữ liệu lưu trữ thời gian phải nhất quán.
- Xuất báo cáo phải khớp với số liệu hiển thị.
- Không tính trùng dữ liệu do JOIN nhiều bảng.
- Không lấy trạng thái đơn hàng làm căn cứ duy nhất để xác định tiền thực nhận.
- Các trường hợp dữ liệu lịch sử thiếu thông tin phải được đánh dấu cần đối soát, không tự suy diễn đã nhận hoặc đã chi tiền.

## 17. TASK 15 – Đảm bảo an toàn tài chính và tính toàn vẹn dữ liệu

Bắt buộc kiểm tra và bổ sung:

- Database Transaction cho các nghiệp vụ thay đổi số dư.
- Idempotency cho webhook thanh toán và GHN.
- Idempotency cho Background Job quyết toán.
- Unique Constraint hoặc cơ chế chống ghi nhận trùng giao dịch.
- Kiểm tra xử lý đồng thời khi rút tiền.
- Kiểm tra xử lý đồng thời giữa khiếu nại và quyết toán.
- Không cho phép cộng tiền hai lần.
- Không cho phép hoàn tiền hai lần.
- Không cho phép chi trả một yêu cầu rút hai lần.
- Không cho phép khấu trừ phí hai lần.
- Không cho phép số dư khả dụng âm.
- Không sử dụng float hoặc double để tính tiền.
- Sử dụng kiểu dữ liệu tiền tệ phù hợp và quy tắc làm tròn thống nhất.
- Lưu lịch sử biến động tài chính.
- Lưu mã tham chiếu và nguồn phát sinh giao dịch.
- Lưu người thực hiện, thời gian và lý do điều chỉnh.
- Kiểm tra phân quyền Admin, Seller và Buyer.
- Không cho phép Seller truy cập dữ liệu tài chính của cửa hàng khác.
- Xác minh webhook và callback từ nguồn đáng tin cậy.

Không xóa hoặc sửa trực tiếp các giao dịch tài chính đã hoàn tất. Nếu cần sửa sai, sử dụng giao dịch điều chỉnh hoặc đảo giao dịch có lịch sử rõ ràng.

Nếu cần Migration, phải đảm bảo an toàn dữ liệu hiện tại, có phương án backfill, đối soát và rollback.

Không tự ý reset Database hoặc xóa lịch sử tài chính.

## 18. TASK 16 – Kiểm thử toàn bộ nghiệp vụ

Viết hoặc cập nhật Unit Test, Integration Test và kiểm thử các trường hợp:

1. Online thanh toán thành công và giao hàng thành công.
2. Online hủy đơn trước khi giao hàng.
3. Online giao hàng thất bại và chuyển hoàn.
4. COD giao hàng thành công và GHN đã chuyển tiền.
5. COD giao hàng thành công nhưng GHN chưa chuyển tiền.
6. COD hết 7 ngày nhưng tiền chưa về sàn vẫn phải cộng ví shop.
7. GHN chuyển COD sau khi shop đã được quyết toán.
8. Khách không nhận hàng COD.
9. Khách không nhận hàng online.
10. Trả hàng toàn bộ.
11. Trả hàng một phần.
12. Hoàn tiền một phần không cần trả hàng.
13. Hoàn tiền toàn bộ không cần trả hàng.
14. Khiếu nại phát sinh trong 7 ngày.
15. Khiếu nại kéo dài quá 7 ngày.
16. Khiếu nại bị từ chối.
17. Shop không phản hồi trong 24 giờ.
18. GHN làm mất hoặc hư hỏng hàng.
19. GHN chuyển thiếu COD.
20. GHN chuyển COD cho nhiều vận đơn trong một kỳ.
21. Sàn thanh toán phí GHN một phần.
22. Shop không đủ số dư để chịu phí.
23. Shop rút tiền khi COD chưa về sàn.
24. Yêu cầu rút tiền bị từ chối.
25. Chuyển khoản cho shop thất bại.
26. Hoàn tiền thất bại.
27. Webhook GHN gửi trùng hoặc sai thứ tự.
28. Webhook thanh toán gửi trùng.
29. Background Job quyết toán chạy nhiều lần.
30. Hệ thống restart trong thời gian chờ quyết toán.
31. Khiếu nại phát sinh đồng thời với Job quyết toán.
32. Đơn hàng có sản phẩm từ nhiều cửa hàng.
33. Đơn hàng có voucher và trợ giá.
34. Đơn hàng có hoa hồng Affiliate.
35. Hoàn tiền sau khi đã ghi nhận hoa hồng Affiliate.
36. Báo cáo tài chính qua nhiều kỳ đối soát.
37. Kiểm tra số liệu giữa Admin, Seller và Database.

Đối với đơn hàng có nhiều cửa hàng, phải quyết toán, tính thời gian bảo vệ, trả hàng và khiếu nại độc lập theo từng đơn hàng của cửa hàng hoặc đơn vị giao hàng phù hợp với cấu trúc hiện tại.

## 19. Yêu cầu về giao diện và trải nghiệm người dùng

- Giữ màu đỏ chủ đạo của Admin Báo chí Online BCA.
- Sử dụng nền trắng, nền xám nhẹ, border mỏng.
- Hạn chế card nhiều màu sắc không cần thiết.
- Tiền vào sử dụng màu xanh.
- Tiền ra sử dụng màu đỏ.
- Tiền đang chờ xử lý sử dụng màu cam.
- Sử dụng thuật ngữ tiếng Việt dễ hiểu.
- Không hiển thị quá nhiều mô tả dài trên dashboard.
- Sử dụng tooltip cho những chỉ số cần giải thích.
- Các bảng phải có tìm kiếm, lọc, phân trang và xem chi tiết.
- Có loading, empty state và error state.
- Các nút thao tác phải đặt đúng ngữ cảnh nghiệp vụ.
- Không sử dụng dữ liệu mock khi hệ thống đã có API thực tế.
- Đảm bảo responsive.
- Tận dụng các component và design system hiện tại.

## 20. Thứ tự triển khai

Thực hiện lần lượt:

Giai đoạn 1: Kiểm tra source code, Database và nghiệp vụ hiện tại.

Giai đoạn 2: Chuẩn hóa trạng thái, quy trình giao hàng và thanh toán.

Giai đoạn 3: Sửa quy trình trả hàng, khiếu nại và hoàn tiền.

Giai đoạn 4: Sửa Background Job quyết toán 7 ngày và ví cửa hàng.

Giai đoạn 5: Chuẩn hóa đối soát GHN và công nợ.

Giai đoạn 6: Sửa các API thống kê và công thức tài chính.

Giai đoạn 7: Thiết kế lại toàn bộ giao diện tài chính Admin.

Giai đoạn 8: Đồng bộ các thay đổi sang Seller và Buyer.

Giai đoạn 9: Kiểm thử, build và rà soát dữ liệu.

Không chỉ sửa Frontend khi Backend và dữ liệu chưa đúng.

Không thay đổi các module không liên quan.

Các chính sách chưa được xác định rõ hoặc thay đổi có nguy cơ ảnh hưởng dữ liệu tài chính thật phải được báo cáo và xác nhận trước khi thực hiện.

## 21. Kết quả cần bàn giao

Sau khi hoàn thành, cung cấp báo cáo gồm:

- Các lỗi nghiệp vụ đã phát hiện.
- Nguyên nhân của từng lỗi.
- Những bảng và trường Database đã thay đổi.
- Migration đã tạo.
- Những API đã sửa hoặc bổ sung.
- Những Service và Background Job đã sửa.
- Quy trình trạng thái trước và sau khi sửa.
- Công thức tính từng chỉ số tài chính.
- Những trang giao diện đã thiết kế lại.
- Kết quả kiểm thử.
- Kết quả build Backend và Frontend.
- Các vấn đề còn tồn tại.
- Các chính sách cần xác nhận thêm.
- Các cấu hình hoặc dữ liệu thực tế cần bổ sung từ GHN và cổng thanh toán.

Không báo cáo hoàn thành nếu chưa kiểm tra hoặc chưa chạy được các nghiệp vụ tương ứng.

## 22. Nguyên tắc quan trọng nhất

Giao hàng thành công không đồng nghĩa đã quyết toán.

Khách đã thanh toán không đồng nghĩa sàn đã nhận tiền.

GHN đã thu COD không đồng nghĩa GHN đã chuyển COD về sàn.

Đã quyết toán không đồng nghĩa shop đã rút tiền.

Cộng tiền vào ví shop không phải tiền thực chi.

Hết 7 ngày không được giải phóng tiền nếu vẫn còn tranh chấp.

Hết 7 ngày và đủ điều kiện thì phải tự động cộng tiền vào ví shop, kể cả GHN chưa chuyển COD về sàn.

GHN chuyển COD về sàn sau khi đã quyết toán không được làm tăng số dư shop lần thứ hai.

Toàn bộ hệ thống phải đảm bảo dòng tiền chính xác, minh bạch, không trùng lặp, có khả năng truy vết và dễ dàng đối soát.