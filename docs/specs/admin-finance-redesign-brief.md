# TASK: Thiết kế lại và hoàn thiện module Quản lý tài chính Admin Marketplace

## 1. Mục tiêu

Kiểm tra toàn bộ source code Frontend, Backend, Database, API và nghiệp vụ tài chính hiện tại của sàn thương mại điện tử Nghệ Thuật Số.

Thiết kế lại toàn bộ module Quản lý tài chính dành cho Admin theo hướng chuyên nghiệp, hiện đại, dễ nhìn, dễ quản lý, dễ theo dõi dòng tiền và đối soát tài chính.

Hệ thống phải phân biệt chính xác:

- Tổng giá trị khách hàng thanh toán.
- Tiền thực tế sàn đã nhận.
- Tiền COD đơn vị vận chuyển đang giữ.
- Doanh thu thực tế của sàn.
- Chi phí sàn phải chịu.
- Tiền sàn phải trả cho cửa hàng.
- Tiền thực tế đã chuyển cho cửa hàng.
- Các khoản phải thu, phải trả và công nợ.
- Các khoản hoàn tiền và điều chỉnh tài chính.

**QUAN TRỌNG:**

- Không thiết kế lại trang Cài đặt tài chính/Cấu hình tài chính hiện tại.
- Không thay đổi giao diện, cấu trúc, API hoặc logic của module cấu hình tài chính.
- Tiếp tục sử dụng các chính sách và thông số tài chính đã được cấu hình trong hệ thống.
- Không hardcode tỷ lệ phí, thời gian quyết toán hoặc các giá trị đã có trong cấu hình.
- Không tự ý thay đổi nghiệp vụ đã thống nhất.
- Không sử dụng dữ liệu mock trong giao diện chính thức.

## 2. Kiểm tra hệ thống hiện tại trước khi triển khai

Trước khi sửa code, cần rà soát:

- Database liên quan đến đơn hàng, thanh toán, ví cửa hàng, giao dịch, voucher, vận chuyển, hoàn tiền, Affiliate và yêu cầu rút tiền.
- Quy trình thanh toán online và COD.
- Quy trình giao hàng, giao hàng thất bại và hoàn hàng.
- Quy trình GHN thu hộ và chuyển tiền COD về sàn.
- Quy trình thanh toán phí vận chuyển cho GHN.
- Quy trình tự động quyết toán và cộng tiền vào ví cửa hàng.
- Quy trình xử lý khiếu nại, trả hàng và hoàn tiền.
- Cách tính phí sàn, voucher sàn, voucher shop và phí vận chuyển.
- Các API, background job, webhook và service tài chính hiện tại.
- Các trang tài chính đang có trong Admin.

Xác định những nghiệp vụ đang sai, thiếu, trùng lặp hoặc chưa nhất quán.

Ưu tiên tái sử dụng bảng, service, API và component hiện có. Chỉ bổ sung hoặc điều chỉnh khi thực sự cần thiết.

Không xóa dữ liệu tài chính lịch sử. Nếu cần thay đổi Database phải sử dụng migration an toàn.

## 3. Tổ chức lại sidebar Quản lý tài chính

Tổ chức các trang như sau:

1. Tổng quan tài chính.
2. Giao dịch & dòng tiền.
3. Đối soát vận chuyển.
4. Thanh toán cửa hàng.
5. Yêu cầu rút tiền.
6. Hoàn tiền đơn hàng.
7. Doanh thu & chi phí.
8. Báo cáo tài chính.
9. Cài đặt tài chính.

Mục Cài đặt tài chính giữ nguyên trang và chức năng hiện tại, không triển khai thiết kế lại.

Tránh tạo nhiều trang có chức năng trùng lặp.

## 4. Thiết kế trang Tổng quan tài chính

Đây là dashboard tổng hợp tài chính toàn sàn, không phải dashboard doanh số bán hàng của cửa hàng.

### 4.1. Bộ lọc thời gian

Hỗ trợ:

- Hôm nay.
- Hôm qua.
- Tuần này.
- Tháng này.
- Quý này.
- Năm nay.
- Khoảng thời gian tùy chọn.

Sử dụng múi giờ Asia/Ho_Chi_Minh.

### 4.2. Nhóm chỉ số thanh toán

Hiển thị các card:

- Tổng tiền khách hàng đã thanh toán.
- Tổng tiền thanh toán online.
- Tổng tiền COD đã thu hộ.
- Tổng tiền thực tế sàn đã nhận.

Tổng tiền khách hàng đã thanh toán bao gồm tiền online thành công và tiền COD đã thực sự thu hộ, không tính đơn chưa thanh toán hoặc giao hàng thất bại chưa thu tiền.

Tiền thực tế sàn đã nhận chỉ bao gồm các khoản đã xác nhận về tài khoản của sàn.

Không nhầm lẫn giá trị đơn hàng được tạo với số tiền đã thanh toán.

### 4.3. Nhóm chỉ số doanh thu và chi phí

Hiển thị:

- Tổng doanh thu phí sàn.
- Tổng tiền cửa hàng được hưởng.
- Tổng phí vận chuyển phát sinh.
- Tổng chi phí vận chuyển do sàn chịu.
- Tổng chi phí voucher sàn.
- Tổng chi phí Affiliate do sàn chịu.
- Tổng chi phí khác.
- Kết quả hoạt động tạm tính.

Phân biệt tổng phí vận chuyển phát sinh với phần phí thực tế do sàn chịu.

### 4.4. Nhóm công nợ và nghĩa vụ thanh toán

Hiển thị:

- Tiền COD chờ GHN chuyển về.
- Tiền online chờ cổng thanh toán chuyển về, nếu có.
- Tiền đơn hàng chờ quyết toán cho shop.
- Tổng số dư khả dụng của các shop.
- Tổng số dư bị đóng băng.
- Tổng tiền yêu cầu rút đang xử lý.
- Tổng phí vận chuyển chưa thanh toán.
- Tổng tiền hoàn khách chờ xử lý.
- Khoản phải thu hồi từ cửa hàng, nếu có.

Các chỉ số công nợ phải phản ánh số dư tại thời điểm báo cáo, không đơn thuần cộng giao dịch phát sinh trong khoảng thời gian được chọn.

Không cộng trùng số dư khả dụng với số tiền đang được giữ để rút.

### 4.5. Biểu đồ

Thiết kế các biểu đồ:

- Tiền thực thu và tiền thực chi theo thời gian.
- Doanh thu và chi phí của sàn.
- Tỷ trọng thanh toán online và COD.
- Biến động tiền COD chưa đối soát.

### 4.6. Cảnh báo tài chính

Hiển thị các vấn đề cần xử lý:

- COD quá hạn đối soát.
- Chênh lệch tiền đối soát.
- Yêu cầu rút tiền chưa xử lý.
- Hoàn tiền đang chờ xử lý.
- Phí vận chuyển đến hạn thanh toán.
- Thiếu hụt nguồn tiền thanh toán.
- Giao dịch tài chính thất bại.

Cho phép bấm vào từng chỉ số hoặc cảnh báo để chuyển đến trang quản lý tương ứng với bộ lọc phù hợp.

## 5. Thiết kế trang Giao dịch & dòng tiền

Quản lý toàn bộ lịch sử giao dịch tài chính phát sinh trên hệ thống.

Chia thành các tab:

- Tất cả giao dịch.
- Tiền thực thu.
- Tiền thực chi.
- Ghi nhận nội bộ.
- Điều chỉnh tài chính.

Các loại giao dịch cần quản lý:

- Khách thanh toán online.
- GHN thu hộ COD.
- GHN chuyển tiền COD về sàn.
- Cổng thanh toán chuyển tiền về sàn.
- Ghi nhận phí sàn.
- Cộng tiền vào ví cửa hàng.
- Giữ tiền yêu cầu rút.
- Chuyển tiền cho cửa hàng.
- Thanh toán phí vận chuyển.
- Hoàn tiền cho khách hàng.
- Ghi nhận chi phí voucher sàn.
- Ghi nhận hoa hồng Affiliate.
- Thu hồi tiền từ cửa hàng.
- Điều chỉnh và đảo giao dịch.

Bảng danh sách gồm:

- Mã giao dịch.
- Loại giao dịch.
- Nội dung giao dịch.
- Mã đơn hàng hoặc mã tham chiếu.
- Đối tượng liên quan.
- Số tiền.
- Trạng thái.
- Thời gian phát sinh.
- Thao tác xem chi tiết.

Hỗ trợ tìm kiếm, lọc, phân trang và xuất Excel.

Lưu ý: Cộng tiền vào ví shop, ghi nhận phí sàn hoặc ghi nhận chi phí voucher không đồng nghĩa với việc tiền đã thực sự vào hoặc ra khỏi tài khoản ngân hàng.

Không tính trùng các giao dịch ghi nhận nội bộ vào báo cáo dòng tiền thực tế.

## 6. Thiết kế trang Đối soát vận chuyển

Quản lý toàn bộ tài chính giữa sàn và đơn vị vận chuyển GHN.

### 6.1. Đối soát tiền COD

Hiển thị:

- Tổng COD đã thu hộ.
- Tổng COD đã chuyển về sàn.
- Tổng COD chưa chuyển về.
- COD đang đối soát.
- COD quá hạn.
- Chênh lệch đối soát.

### 6.2. Đối soát phí vận chuyển

Hiển thị:

- Tổng phí giao hàng.
- Tổng phí giao hàng thành công.
- Tổng phí giao hàng thất bại.
- Tổng phí hoàn hàng.
- Tổng phụ phí phát sinh.
- Tổng phí đã thanh toán.
- Tổng phí chưa thanh toán.

### 6.3. Danh sách kỳ đối soát

Thông tin gồm:

- Mã kỳ đối soát.
- Đơn vị vận chuyển.
- Thời gian bắt đầu và kết thúc.
- Số lượng vận đơn.
- Tổng COD thu hộ.
- Tổng COD đã nhận.
- Tổng phí vận chuyển.
- Tổng phí đã thanh toán.
- Chênh lệch.
- Trạng thái.
- Ngày xác nhận.

Cho phép xem chi tiết từng kỳ, từng vận đơn, chứng từ và lịch sử xử lý.

Có thể nhập hoặc đồng bộ dữ liệu đối soát tùy theo khả năng tích hợp GHN hiện tại.

Không tự động đánh dấu đã nhận tiền chỉ vì GHN báo giao hàng thành công.

### 6.4. Nguyên tắc dòng tiền GHN

Áp dụng mô hình nghiệp vụ đã thống nhất:

- GHN thu hộ COD từ khách hàng.
- GHN chuyển toàn bộ tiền COD thu hộ về sàn theo kỳ.
- Sàn thanh toán phí vận chuyển cho GHN theo kỳ.
- Tiền COD và phí vận chuyển được quản lý độc lập.
- Không tự động cấn trừ phí vận chuyển vào tiền COD.

Nếu dữ liệu đối soát thực tế từ GHN khác mô hình trên, cần hiển thị chênh lệch để Admin kiểm tra, không tự ý thay đổi nghiệp vụ.

## 7. Thiết kế trang Thanh toán cửa hàng

Quản lý số tiền sàn phải trả cho từng cửa hàng.

### 7.1. Tổng quan

Hiển thị:

- Tổng tiền cửa hàng được hưởng.
- Tổng tiền chờ quyết toán.
- Tổng số dư khả dụng.
- Tổng số dư đóng băng.
- Tổng tiền đang yêu cầu rút.
- Tổng tiền đã thanh toán.
- Tổng tiền cần thu hồi.

### 7.2. Danh sách cửa hàng

Bảng gồm:

- Logo và tên cửa hàng.
- Tổng doanh số.
- Giảm giá do cửa hàng tài trợ.
- Tổng phí sàn.
- Tổng tiền cửa hàng được hưởng.
- Tiền chờ quyết toán.
- Số dư khả dụng.
- Tiền đang yêu cầu rút.
- Tổng tiền đã rút.
- Công nợ cần thu hồi.
- Thao tác xem chi tiết.

### 7.3. Chi tiết tài chính cửa hàng

Hiển thị các tab:

- Tổng quan.
- Đơn hàng chờ quyết toán.
- Lịch sử cộng tiền.
- Lịch sử rút tiền.
- Giao dịch điều chỉnh.
- Công nợ và khoản thu hồi.

Cho phép xem chi tiết cách tính số tiền shop được hưởng theo từng đơn hàng.

### 7.4. Quy trình tự động quyết toán

Kiểm tra và đảm bảo quy trình:

1. Đơn hàng giao thành công.
2. Ghi nhận số tiền shop được hưởng vào khoản chờ quyết toán.
3. Chờ hết thời gian bảo đảm theo cấu hình hiện tại, mặc định theo chính sách đã thống nhất là 7 ngày.
4. Kiểm tra trạng thái trả hàng, hoàn tiền và khiếu nại.
5. Nếu đủ điều kiện, tự động cộng tiền vào ví khả dụng của shop.
6. Nếu đang tranh chấp, giữ lại khoản tiền liên quan cho đến khi xử lý xong.

**Đặc biệt quan trọng đối với COD:**

Không phụ thuộc vào việc GHN đã chuyển tiền COD về sàn hay chưa.

Khi đơn hàng đủ điều kiện quyết toán, hệ thống vẫn phải tự động cộng tiền vào ví shop.

Khoản COD chưa nhận tiếp tục được ghi nhận là khoản phải thu từ GHN.

Background job phải đảm bảo idempotency, không cộng tiền nhiều lần cho cùng một khoản quyết toán.

## 8. Thiết kế trang Yêu cầu rút tiền

Thiết kế trang dành cho Admin và kế toán xử lý yêu cầu rút tiền của cửa hàng.

Các card tổng quan:

- Tổng tiền chờ xử lý.
- Tổng tiền đang thanh toán.
- Tổng tiền đã thanh toán.
- Số lượng yêu cầu chờ xử lý.

Các tab:

- Tất cả.
- Chờ xử lý.
- Đang thanh toán.
- Thành công.
- Từ chối hoặc thất bại.

Thông tin danh sách:

- Mã yêu cầu.
- Cửa hàng.
- Số tiền yêu cầu.
- Phí rút tiền, nếu có.
- Số tiền thực nhận.
- Ngân hàng hưởng thụ.
- Thời gian yêu cầu.
- Trạng thái.
- Thao tác.

Trang chi tiết yêu cầu rút tiền:

- Thông tin cửa hàng.
- Thông tin tài khoản ngân hàng hưởng thụ.
- Số tiền cần chuyển.
- Mã QR chuyển khoản.
- Nội dung chuyển khoản.
- Lịch sử xử lý.
- Chứng từ chuyển khoản.
- Người xử lý.
- Nút xác nhận thanh toán.
- Nút từ chối kèm lý do.

Đảm bảo:

- Khi shop gửi yêu cầu, giữ số tiền tương ứng khỏi số dư khả dụng.
- Không cho phép rút vượt số dư khả dụng.
- Khi thanh toán thành công, ghi nhận tiền thực chi.
- Khi từ chối hoặc xác nhận giao dịch thất bại, hoàn lại số tiền đã giữ.
- Nếu chưa xác định được giao dịch ngân hàng thành công hay thất bại, không tự động hoàn số dư hoặc chuyển tiền lần nữa.
- Không cho phép xác nhận thanh toán trùng lặp.

## 9. Thiết kế trang Hoàn tiền đơn hàng

Quản lý toàn bộ các khoản hoàn tiền phát sinh từ:

- Hủy đơn hàng.
- Giao hàng thất bại có phát sinh khoản cần hoàn.
- Trả hàng hoàn tiền.
- Hoàn tiền một phần.
- Khiếu nại được chấp nhận.

Các chỉ số:

- Tổng tiền chờ hoàn.
- Tổng tiền đang hoàn.
- Tổng tiền đã hoàn.
- Tổng tiền hoàn thất bại.
- Tổng tiền cần thu hồi từ shop.

Bảng danh sách:

- Mã yêu cầu hoàn tiền.
- Mã đơn hàng.
- Khách hàng.
- Cửa hàng.
- Phương thức thanh toán ban đầu.
- Số tiền khách đã thanh toán.
- Số tiền cần hoàn.
- Lý do.
- Trạng thái.
- Thời gian.
- Thao tác.

Trang chi tiết phải thể hiện đầy đủ:

- Giá trị hàng hóa.
- Voucher shop.
- Voucher sàn.
- Tiền khách thực trả.
- Tiền hoàn khách.
- Phí sàn cần điều chỉnh.
- Chi phí voucher sàn cần điều chỉnh.
- Tiền cần thu hồi từ shop.
- Phí giao hàng.
- Phí hoàn hàng.
- Bên chịu từng khoản chi phí.
- Chứng từ hoàn tiền.
- Lịch sử xử lý.

### Nguyên tắc xử lý

Nếu đơn hàng chưa quyết toán:

- Điều chỉnh khoản tiền đang chờ quyết toán của shop.
- Không tạo giao dịch trừ ví khả dụng nếu tiền chưa được cộng vào ví.

Nếu đơn hàng đã quyết toán:

- Tạo giao dịch điều chỉnh hoặc thu hồi từ shop.
- Nếu số dư không đủ, ghi nhận công nợ cần thu hồi.
- Không tự ý xóa hoặc sửa giao dịch cộng tiền ban đầu.

Đối với COD giao hàng thất bại và khách chưa thanh toán, không tạo giao dịch hoàn tiền cho khách.

Phí giao hàng và phí hoàn hàng được xác định theo nguyên nhân và chính sách tài chính hiện tại.

Không tự ý mặc định toàn bộ phí hoàn hàng do sàn hoặc shop chịu.

## 10. Thiết kế trang Doanh thu & chi phí

Đây là trang theo dõi kết quả kinh doanh của chính sàn thương mại điện tử.

### 10.1. Doanh thu của sàn

Bao gồm các khoản thực sự thuộc về sàn:

- Phí hoa hồng bán hàng.
- Phí dịch vụ.
- Phí quảng cáo, nếu có.
- Các nguồn doanh thu khác đang được hỗ trợ.

Hiển thị doanh thu ghi nhận, doanh thu điều chỉnh và doanh thu sau điều chỉnh.

Không đưa toàn bộ tiền khách thanh toán hoặc tiền shop được hưởng vào doanh thu của sàn.

### 10.2. Chi phí của sàn

Bao gồm:

- Chi phí voucher do sàn tài trợ.
- Chi phí trợ giá vận chuyển.
- Phí thanh toán online.
- Hoa hồng Affiliate do sàn chịu.
- Phí giao hàng thất bại do sàn chịu.
- Phí hoàn hàng do sàn chịu.
- Chi phí vận hành khác đã được ghi nhận.

Không tính voucher shop vào chi phí của sàn.

Không tính phần phí vận chuyển do khách hàng hoặc cửa hàng chịu thành chi phí sàn nếu khoản đó chỉ được thu hộ, chi hộ.

### 10.3. Kết quả hoạt động

Hiển thị:

- Tổng doanh thu.
- Tổng chi phí.
- Kết quả hoạt động tạm tính.
- Tỷ lệ chi phí trên doanh thu.
- Biểu đồ doanh thu và chi phí theo thời gian.
- Cơ cấu chi phí.

Công thức:

Kết quả hoạt động tạm tính = Doanh thu sau điều chỉnh − Tổng chi phí sau điều chỉnh.

Không gọi đây là lợi nhuận ròng nếu hệ thống chưa ghi nhận đầy đủ thuế và các chi phí kế toán khác.

## 11. Kiểm tra nghiệp vụ Voucher và phí sàn

Hệ thống có hai loại voucher:

- Voucher shop: Chi phí do cửa hàng chịu.
- Voucher sàn: Chi phí do sàn chịu.

Phải lưu và ghi nhận độc lập hai khoản này.

### Trường hợp chỉ sử dụng voucher shop

- Giảm giá trị hàng hóa mà shop được hưởng.
- Phí sàn tính theo cơ sở tính phí đã cấu hình.
- Sàn không chịu chi phí voucher shop.

### Trường hợp chỉ sử dụng voucher sàn

- Giảm số tiền khách phải thanh toán.
- Không làm giảm quyền lợi của shop chỉ vì khách sử dụng voucher sàn.
- Sàn ghi nhận riêng khoản chi phí tài trợ voucher.
- Phí sàn vẫn ghi nhận đầy đủ theo chính sách.

### Trường hợp sử dụng cả hai voucher

- Shop chịu phần voucher shop.
- Sàn chịu phần voucher sàn.
- Hai khoản giảm giá phải được lưu riêng.
- Không tính trùng hoặc khấu trừ sai bên chịu chi phí.

### Ví dụ minh họa

Giả sử:

- Giá sản phẩm: 1.000.000đ.
- Voucher shop: 100.000đ.
- Voucher sàn: 50.000đ.
- Phí sàn: 10% trên giá sau giảm của shop.

Kết quả:

- Khách thanh toán: 850.000đ.
- Sàn tài trợ voucher: 50.000đ.
- Giá trị hàng hóa sau voucher shop: 900.000đ.
- Doanh thu phí sàn: 90.000đ.
- Shop được hưởng: 810.000đ.

Sàn phải ghi nhận riêng:

- Doanh thu phí sàn: 90.000đ.
- Chi phí voucher sàn: 50.000đ.

**Tuyệt đối không lấy voucher sàn trừ trực tiếp vào doanh thu phí sàn để ghi nhận phí sàn còn 40.000đ.**

Ví dụ trên chỉ minh họa nghiệp vụ, không được hardcode tỷ lệ phí vào source code.

### Khi hoàn hàng, hoàn tiền

- Hoàn tiền dựa trên số tiền khách thực tế đã thanh toán và chính sách hoàn tiền.
- Điều chỉnh riêng giá trị hàng hóa của shop.
- Điều chỉnh riêng phí sàn theo chính sách.
- Điều chỉnh riêng chi phí voucher sàn.
- Không lấy phí sàn để bù trực tiếp khoản voucher sàn.
- Không hoàn tiền vượt quá số tiền khách đủ điều kiện được hoàn.
- Đối với hoàn tiền một phần, sử dụng giá trị voucher và phí đã được phân bổ cho từng sản phẩm hoặc dòng đơn hàng.
- Sử dụng dữ liệu tài chính tại thời điểm đặt hàng, không tính lại theo cấu hình hiện tại.

## 12. Thiết kế trang Báo cáo tài chính

Cung cấp các loại báo cáo:

- Báo cáo tổng hợp tài chính.
- Báo cáo dòng tiền thực tế.
- Báo cáo doanh thu sàn.
- Báo cáo chi phí sàn.
- Báo cáo công nợ vận chuyển.
- Báo cáo công nợ cửa hàng.
- Báo cáo thanh toán cửa hàng.
- Báo cáo hoàn tiền.
- Báo cáo chi phí voucher.
- Báo cáo kết quả hoạt động.

Hỗ trợ:

- Lọc theo thời gian.
- Lọc theo cửa hàng.
- Lọc theo phương thức thanh toán.
- Lọc theo đơn vị vận chuyển.
- Xem chi tiết số liệu.
- Xuất Excel theo bộ lọc.

Số liệu giữa dashboard, báo cáo, giao dịch và trang chi tiết phải nhất quán khi sử dụng cùng phạm vi dữ liệu và nguyên tắc ghi nhận.

## 13. Yêu cầu Backend và Database

Kiểm tra và hoàn thiện kiến trúc tài chính hiện tại.

Đảm bảo:

- Có lịch sử giao dịch tài chính rõ ràng.
- Phân biệt tiền thực thu, thực chi, doanh thu, chi phí và công nợ.
- Lưu snapshot giá trị tài chính tại thời điểm phát sinh đơn hàng.
- Lưu riêng voucher shop, voucher sàn, phí sàn và phí vận chuyển.
- Hỗ trợ đơn hàng nhiều sản phẩm, nhiều cửa hàng.
- Hỗ trợ hoàn tiền toàn phần và một phần.
- Không tính trùng tiền của đơn tổng và đơn theo từng cửa hàng.
- Sử dụng decimal hoặc kiểu dữ liệu tiền tệ chính xác, không sử dụng float/double.
- Có database transaction khi xử lý số dư ví.
- Có cơ chế chống giao dịch trùng lặp.
- Xử lý concurrency khi rút tiền và quyết toán.
- Xác thực webhook thanh toán và vận chuyển.
- Có audit log cho mọi thao tác tài chính của Admin.
- Không sửa hoặc xóa giao dịch tài chính đã hoàn tất.
- Sử dụng giao dịch điều chỉnh hoặc đảo giao dịch khi cần sửa sai.
- Phân quyền rõ ràng giữa Admin và kế toán.
- Không cho phép Frontend tự quyết định số tiền tài chính.
- Tất cả công thức tài chính phải được xử lý tại Backend.

Không tạo thêm nhiều bảng có cùng mục đích với các bảng hiện tại.

## 14. Yêu cầu thiết kế UI/UX

Thiết kế toàn bộ module theo phong cách Admin Dashboard thương mại điện tử chuyên nghiệp.

Yêu cầu:

- Giữ nguyên nhận diện thương hiệu và màu chủ đạo của Admin hiện tại.
- Giao diện sáng, sạch, hiện đại.
- Bố cục gọn gàng, dễ đọc, dễ quản lý.
- Không sử dụng quá nhiều màu sắc.
- Không sử dụng gradient hoặc hiệu ứng trang trí không cần thiết.
- Các card thống kê có kích thước hợp lý, không quá cao.
- Phân nhóm chỉ số tài chính theo đúng nghiệp vụ.
- Không dồn toàn bộ chỉ số vào một khu vực.
- Sử dụng màu xanh cho trạng thái thành công, màu đỏ cho lỗi hoặc quá hạn, màu cam cho trạng thái chờ xử lý.
- Không lạm dụng màu trạng thái cho tất cả số liệu.
- Bảng dữ liệu chuyên nghiệp, căn phải các cột số tiền.
- Định dạng tiền tệ Việt Nam thống nhất.
- Bộ lọc và tìm kiếm dễ sử dụng.
- Có loading skeleton, empty state và error state.
- Hỗ trợ responsive.
- Có phân trang phía server đối với danh sách lớn.
- Có tooltip giải thích các chỉ số tài chính dễ gây nhầm lẫn.
- Không hiển thị các card hoặc biểu đồ không có giá trị quản lý thực tế.
- Không làm lại sidebar tổng thể của Admin ngoài nhóm menu tài chính cần điều chỉnh.

Giữ nguyên toàn bộ giao diện trang Cài đặt tài chính.

## 15. Kiểm thử nghiệp vụ

Kiểm thử tối thiểu các trường hợp:

1. Đơn thanh toán online thành công.
2. Đơn COD giao thành công nhưng GHN chưa chuyển tiền.
3. Đơn COD đã được đối soát.
4. Đơn đủ thời gian quyết toán tự động cộng ví shop.
5. Đơn đang khiếu nại chưa được quyết toán.
6. Đơn giao thất bại, khách không nhận hàng.
7. Đơn phát sinh phí hoàn hàng.
8. Đơn hoàn tiền trước khi quyết toán.
9. Đơn hoàn tiền sau khi quyết toán.
10. Đơn chỉ sử dụng voucher shop.
11. Đơn chỉ sử dụng voucher sàn.
12. Đơn sử dụng cả hai voucher.
13. Đơn được miễn phí vận chuyển do sàn tài trợ.
14. Đơn nhiều sản phẩm và nhiều cửa hàng.
15. Đơn hoàn tiền một phần.
16. Shop yêu cầu rút tiền thành công.
17. Yêu cầu rút tiền bị từ chối.
18. Giao dịch ngân hàng thất bại hoặc chưa xác định kết quả.
19. Background job chạy lặp lại.
20. Webhook gửi trùng nhiều lần.
21. Đối soát GHN có chênh lệch.
22. Shop không đủ số dư để thu hồi tiền hoàn hàng.
23. Sàn chưa nhận COD nhưng shop đã đủ điều kiện rút tiền.
24. Kiểm tra tính nhất quán giữa các báo cáo tài chính.

## 16. Thứ tự triển khai

**Giai đoạn 1:** Rà soát source code, Database, API và nghiệp vụ hiện tại. Xác định vấn đề và lập danh sách các file, bảng, service cần điều chỉnh.

**Giai đoạn 2:** Hoàn thiện Database và Backend, chuẩn hóa công thức tài chính, quy trình quyết toán, hoàn tiền, rút tiền và đối soát.

**Giai đoạn 3:** Hoàn thiện API thống kê, giao dịch, công nợ và báo cáo.

**Giai đoạn 4:** Thiết kế lại toàn bộ các trang tài chính Admin theo yêu cầu.

**Giai đoạn 5:** Kết nối dữ liệu thực tế từ API vào giao diện.

**Giai đoạn 6:** Kiểm thử toàn bộ nghiệp vụ, kiểm tra chênh lệch số liệu, sửa lỗi và tối ưu hiệu năng.

## 17. Kết quả bàn giao

Sau khi hoàn thành, báo cáo rõ:

- Các vấn đề nghiệp vụ đã phát hiện.
- Các nghiệp vụ đã sửa.
- Các bảng Database đã bổ sung hoặc điều chỉnh.
- Các API đã tạo hoặc cập nhật.
- Các trang đã thiết kế lại.
- Công thức tính từng chỉ số tài chính.
- Quy trình dòng tiền online và COD.
- Quy trình quyết toán, hoàn tiền và rút tiền.
- Kết quả kiểm thử.
- Các vấn đề còn tồn tại hoặc cần xác nhận thêm.

Không chỉ phân tích hoặc đề xuất. Hãy trực tiếp triển khai trên source code hiện tại, đảm bảo Frontend, Backend và Database hoạt động đồng bộ.

**YÊU CẦU CUỐI CÙNG: Tuyệt đối giữ nguyên trang Cài đặt tài chính và module cấu hình tài chính hiện tại. Chỉ đọc và sử dụng các thông số đã được cấu hình để phục vụ nghiệp vụ và các trang quản lý tài chính mới.**