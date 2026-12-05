# TASK: Tái cấu trúc module quản lý giới thiệu bạn bè bên Admin

Hãy kiểm tra toàn bộ source code Frontend, Backend, API, Database và các nghiệp vụ hiện tại liên quan đến chức năng giới thiệu bạn bè. Sau đó thực hiện tái cấu trúc module theo các yêu cầu dưới đây.

## 1. Thay đổi cơ chế quản lý chương trình giới thiệu

Hiện tại hệ thống đang yêu cầu admin tạo chương trình Top 50 cho từng tháng và chương trình Rank cho từng năm. Cơ chế này không phù hợp với nghiệp vụ vận hành lâu dài.

Thay đổi sang cơ chế quản lý chính sách giới thiệu bạn bè có hiệu lực liên tục.

- Admin chỉ cần thiết lập chính sách thưởng ban đầu một lần.
- Hệ thống tự động khởi tạo kỳ thống kê tháng và năm.
- Tự động ghi nhận lượt giới thiệu, tính bảng xếp hạng, xác định Rank, tổng kết và phát thưởng.
- Khi kết thúc tháng hoặc năm, hệ thống tự động chuyển sang kỳ tiếp theo.
- Nếu không có chính sách mới, tiếp tục sử dụng chính sách hiện tại.
- Admin không cần tạo hoặc công bố chương trình thủ công mỗi tháng, mỗi năm.
- Các kỳ đã kết thúc phải lưu lại kết quả, chính sách áp dụng và lịch sử trao thưởng.

Loại bỏ các chức năng tạo chương trình thủ công, công bố chương trình từng kỳ và dropdown lựa chọn chương trình bản nháp khỏi giao diện quản lý chính.

## 2. Thiết kế lại toàn bộ giao diện Admin

Giữ nguyên phong cách thiết kế hiện tại của hệ thống Báo chí Online BCA:

- Màu đỏ chủ đạo theo theme hiện tại.
- Sidebar và header màu trắng.
- Nền nội dung màu xám nhạt.
- Card màu trắng, viền nhẹ, bo góc vừa phải.
- Sử dụng typography, button, icon, spacing và các component hiện có.
- Không thay đổi sidebar hoặc header chung của hệ thống.
- Không sử dụng giao diện màu xanh, gradient hoặc hiệu ứng trang trí quá mức.

Tiêu đề trang: **Giới thiệu bạn bè**

Mô tả: Quản lý chính sách, hoạt động giới thiệu và trao thưởng toàn hệ thống.

Trang chỉ có 4 tab chính:

1. Tổng quan.
2. Bảng xếp hạng.
3. Trao thưởng.
4. Chính sách thưởng.

Không tạo tab Lịch sử giới thiệu riêng.

Không hiển thị nút Tạo chương trình, Lịch sử chính sách hoặc Cập nhật chính sách ở khu vực tiêu đề chung của trang.

## 3. Thiết kế tab Tổng quan

Thiết kế theo hình ảnh giao diện tham chiếu đã cung cấp.

### 3.1. Bố cục

Chia khu vực nội dung chính thành hai cột:

- Cột trái chiếm khoảng 67% chiều rộng.
- Cột phải chiếm khoảng 33% chiều rộng.
- Khoảng cách giữa hai cột khoảng 16px.

Cột trái gồm 4 card thống kê nằm trên cùng một hàng và biểu đồ lượt giới thiệu nằm bên dưới.

Tổng chiều rộng của 4 card thống kê, bao gồm khoảng cách giữa các card, phải bằng đúng chiều rộng card biểu đồ bên dưới.

Cột phải là card Chính sách đang áp dụng, bắt đầu ngang hàng với 4 card thống kê. Điều chỉnh chiều cao và khoảng cách nội dung để cân đối với toàn bộ khu vực cột trái.

Bên dưới hai cột là card Hoạt động gần đây chiếm toàn bộ chiều rộng.

### 3.2. Các card thống kê

Hiển thị 4 card:

- Người tham gia giới thiệu.
- Tổng lượt giới thiệu.
- Lượt giới thiệu hợp lệ.
- Lượt giới thiệu chưa đủ điều kiện.

Mỗi card có icon, tên chỉ số, giá trị và tỷ lệ thay đổi so với kỳ trước nếu có dữ liệu.

Các chỉ số phải có phạm vi thời gian rõ ràng và thống nhất. Không trộn số liệu toàn hệ thống với số liệu trong tháng mà không ghi chú.

Không sử dụng dữ liệu giả hoặc hardcode số liệu.

### 3.3. Biểu đồ lượt giới thiệu

Hiển thị biểu đồ cột thống kê theo 12 tháng trong năm.

Hai nhóm dữ liệu:

- Tổng lượt giới thiệu.
- Lượt giới thiệu hợp lệ.

Có bộ lọc lựa chọn năm và loại dữ liệu hiển thị.

Sử dụng màu đỏ chủ đạo và đỏ nhạt để phân biệt hai nhóm dữ liệu.

Khi hover vào biểu đồ, hiển thị tháng và số liệu tương ứng.

### 3.4. Chính sách đang áp dụng

Hiển thị:

- Tên và phiên bản chính sách.
- Trạng thái đang áp dụng.
- Ngày bắt đầu hiệu lực.
- Chính sách thưởng Top 50 hàng tháng.
- Chính sách thưởng theo Rank cuối năm.
- Thời điểm tổng kết tháng tiếp theo.
- Thời điểm tổng kết năm tiếp theo.
- Chính sách mới đang chờ áp dụng nếu có.

Có nút **Xem chi tiết chính sách**, khi nhấn chuyển sang tab Chính sách thưởng.

Không đặt nút cập nhật chính sách tại card này.

### 3.5. Hoạt động gần đây

Hiển thị các sự kiện quản trị và vận hành quan trọng:

- Hệ thống tổng kết kỳ tháng.
- Hệ thống tổng kết kỳ năm.
- Hoàn thành phát thưởng.
- Phát thưởng thất bại.
- Công bố chính sách mới.
- Chính sách mới chính thức có hiệu lực.

Không hiển thị danh sách chi tiết người được giới thiệu tại đây.

### 3.6. Các thành phần cần loại bỏ

- Bảng Top 10 hoặc Top 50 tại Tổng quan.
- Bảng thống kê người dùng theo Rank năm tại Tổng quan.
- Danh sách lịch sử giới thiệu tại Tổng quan.
- Dropdown lựa chọn chương trình.
- Các tab lồng nhau không cần thiết.

## 4. Thiết kế tab Bảng xếp hạng

Có hai chế độ:

- Xếp hạng hàng tháng.
- Xếp hạng hàng năm.

### 4.1. Bảng xếp hạng tháng

Có bộ lọc tháng, năm, tìm kiếm người dùng và lọc Top 50 hoặc tất cả.

Các cột:

- Vị trí xếp hạng.
- Người dùng: avatar, họ tên, mã tài khoản.
- Mã giới thiệu.
- Tổng lượt giới thiệu trong tháng.
- Số lượt giới thiệu hợp lệ.
- Số lượt chưa đủ điều kiện.
- Phần thưởng dự kiến.
- Thao tác xem chi tiết.

Hiển thị biểu tượng thứ hạng riêng cho Top 1, Top 2 và Top 3.

Bảng xếp hạng phải được cập nhật dựa trên dữ liệu thực tế.

### 4.2. Bảng xếp hạng năm

Có bộ lọc năm, tìm kiếm người dùng và lọc theo Rank.

Các cột:

- Vị trí xếp hạng.
- Người dùng.
- Mã giới thiệu.
- Tổng lượt giới thiệu trong năm.
- Tổng lượt hợp lệ trong năm.
- Rank hiện tại.
- Tiến độ đạt Rank tiếp theo.
- Bộ phần thưởng tương ứng.
- Thao tác xem chi tiết.

Các mức Rank gồm:

- Đồng.
- Bạc.
- Vàng.
- Bạch kim.
- Kim cương.

Tất cả ngưỡng Rank và phần thưởng phải lấy từ chính sách đang áp dụng cho kỳ tương ứng, không hardcode.

Admin có thể xem bảng xếp hạng của các tháng và năm trước.

## 5. Trang chi tiết người giới thiệu

Khi admin nhấn Xem chi tiết tại bảng xếp hạng, điều hướng sang một trang chi tiết toàn màn hình có nút quay lại.

Không sử dụng popup nhỏ vì có nhiều thông tin cần quản lý.

### 5.1. Thông tin người giới thiệu

Hiển thị:

- Avatar.
- Họ và tên.
- Mã tài khoản.
- Email.
- Số điện thoại.
- Ngày tham gia.
- Mã giới thiệu.
- Trạng thái tài khoản.
- Rank hiện tại.
- Vị trí xếp hạng trong tháng.
- Vị trí xếp hạng trong năm.

### 5.2. Thống kê cá nhân

- Tổng lượt giới thiệu từ trước đến nay.
- Tổng lượt giới thiệu hợp lệ.
- Lượt chưa đủ điều kiện.
- Lượt không hợp lệ.
- Lượt hợp lệ trong tháng.
- Lượt hợp lệ trong năm.

### 5.3. Lịch sử giới thiệu

Chỉ hiển thị lịch sử giới thiệu bên trong trang chi tiết của người giới thiệu.

Thiết kế bảng danh sách những người đã được mời với các cột:

- STT.
- Người được giới thiệu.
- Mã tài khoản.
- Ngày đăng ký.
- Mã đơn hàng đầu tiên.
- Trạng thái đơn hàng.
- Mã định danh thiết bị khi đăng ký.
- Địa chỉ IP khi đăng ký.
- Trạng thái hợp lệ.
- Ngày được ghi nhận hợp lệ.
- Thao tác xem chi tiết.

Các trạng thái cần phân biệt rõ:

- Chưa đặt hàng.
- Đang xử lý đơn hàng.
- Đang giao hàng.
- Đang trong 7 ngày bảo vệ.
- Giới thiệu hợp lệ.
- Chưa đủ điều kiện do đơn bị hủy hoặc hoàn trả.
- Không hợp lệ do vi phạm chính sách.

Có tìm kiếm, lọc trạng thái, lọc khoảng thời gian và phân trang.

### 5.4. Chi tiết người được giới thiệu

Khi admin nhấn xem chi tiết một người được mời, hiển thị đầy đủ:

- Thông tin tài khoản.
- Người đã giới thiệu.
- Mã giới thiệu đã sử dụng.
- Thời điểm đăng ký.
- Mã định danh thiết bị tại thời điểm đăng ký.
- Địa chỉ IP tại thời điểm đăng ký.
- Loại thiết bị, hệ điều hành và nền tảng nếu hệ thống có ghi nhận.
- Thông tin đơn hàng đầu tiên.
- Lịch sử trạng thái đơn hàng.
- Thời điểm giao hàng thành công.
- Thời điểm kết thúc 7 ngày bảo vệ.
- Thông tin hủy đơn, hoàn hàng hoặc khiếu nại nếu có.
- Kết quả xét điều kiện giới thiệu.
- Lý do chưa hợp lệ hoặc không hợp lệ.

Thiết kế timeline để admin dễ dàng theo dõi toàn bộ quá trình từ lúc đăng ký đến lúc được ghi nhận hợp lệ.

### 5.5. Kiểm tra gian lận

Kiểm tra và hiển thị cảnh báo đối với các trường hợp:

- Người giới thiệu và người được giới thiệu sử dụng cùng mã định danh thiết bị.
- Nhiều tài khoản được đăng ký trên cùng thiết bị.
- Nhiều tài khoản đăng ký từ cùng địa chỉ IP.
- Một tài khoản được ghi nhận bởi nhiều người giới thiệu.
- Tài khoản có dấu hiệu tự giới thiệu.
- Hoạt động đặt hàng, hủy đơn hoặc hoàn hàng bất thường.

IP trùng hoặc thiết bị trùng chỉ là dấu hiệu cần kiểm tra, không tự động kết luận gian lận nếu chưa đủ căn cứ.

Sử dụng mã định danh thiết bị do ứng dụng tạo và quản lý phù hợp với Android, iOS và Web. Không sử dụng IMEI, MAC Address hoặc các định danh phần cứng bị hạn chế.

IP phải được ghi nhận từ Backend, xử lý đúng trusted proxy nếu hệ thống sử dụng reverse proxy.

Lưu thông tin thiết bị và IP tại thời điểm đăng ký, không lấy IP hiện tại để thay thế dữ liệu lịch sử.

Giới hạn quyền xem dữ liệu IP và thiết bị, ghi audit log khi admin truy cập thông tin nhạy cảm.

Nếu dữ liệu lịch sử chưa được thu thập thì hiển thị Chưa ghi nhận, không tự tạo dữ liệu giả.

### 5.6. Lịch sử nhận thưởng

Hiển thị lịch sử phần thưởng người dùng đã nhận:

- Kỳ nhận thưởng.
- Vị trí Top tháng hoặc Rank năm.
- Bộ voucher được nhận.
- Thời gian cấp thưởng.
- Trạng thái cấp thưởng.
- Chi tiết voucher.

## 6. Thiết kế tab Trao thưởng

Quản lý toàn bộ quá trình tổng kết và cấp thưởng tự động.

Có hai chế độ:

- Thưởng Top 50 hàng tháng.
- Thưởng Rank cuối năm.

Hiển thị các chỉ số:

- Số người đủ điều kiện nhận thưởng.
- Số người đã nhận thưởng.
- Số người đang chờ cấp thưởng.
- Số trường hợp cấp thưởng thất bại.
- Tổng giá trị voucher đã cấp hoặc giá trị giảm tối đa theo cấu hình.

Bảng lịch sử trao thưởng gồm:

- Kỳ thưởng.
- Người nhận.
- Vị trí xếp hạng hoặc Rank.
- Bộ phần thưởng.
- Phiên bản chính sách áp dụng.
- Thời điểm cấp thưởng.
- Trạng thái.
- Thao tác xem chi tiết.

Admin được phép thực hiện cấp lại đối với trường hợp cấp thưởng thất bại nhưng không được phát trùng phần thưởng.

Không yêu cầu admin tổng kết và phát thưởng thủ công trong quy trình vận hành bình thường.

## 7. Thiết kế tab Chính sách thưởng

Đây là nơi duy nhất admin quản lý, cập nhật và xem lịch sử chính sách.

Chia thành các khu vực:

- Chính sách đang áp dụng.
- Chính sách sắp áp dụng.
- Cấu hình thưởng hàng tháng.
- Cấu hình thưởng cuối năm.
- Điều kiện giới thiệu hợp lệ.
- Lịch sử phiên bản chính sách.

Có nút **Cập nhật chính sách** tại tab này.

### 7.1. Cấu hình phần thưởng Top 50 hàng tháng

Hiển thị dạng bảng, không thiết kế thành quá nhiều card.

Các cột:

- Vị trí hoặc nhóm vị trí.
- Tên bộ phần thưởng.
- Danh sách voucher trong bộ.
- Tổng số voucher mỗi người nhận.
- Tổng giá trị giảm tối đa mỗi người.
- Số người nhận tối đa.
- Tổng ngân sách thưởng tối đa.
- Thao tác chỉnh sửa.

Cho phép admin cấu hình phần thưởng riêng cho từng vị trí hoặc nhóm vị trí từ Top 1 đến Top 50.

Kiểm tra các khoảng vị trí không bị trùng, không bị thiếu và không vượt quá Top 50.

### 7.2. Cấu hình phần thưởng Rank cuối năm

Hiển thị bảng gồm 5 mức Rank: Đồng, Bạc, Vàng, Bạch kim và Kim cương.

Các cột:

- Rank.
- Số lượt giới thiệu hợp lệ tối thiểu.
- Bộ phần thưởng.
- Số lượng voucher.
- Tổng giá trị giảm tối đa của bộ voucher.
- Thao tác chỉnh sửa.

Rank Đồng cũng phải có bộ phần thưởng.

Cho phép chỉnh sửa ngưỡng Rank và bộ voucher của từng Rank.

Kiểm tra các ngưỡng Rank phải tăng dần và không bị trùng.

Người dùng nhận bộ phần thưởng tương ứng với Rank đạt được khi tổng kết cuối năm, theo quy tắc của chính sách.

### 7.3. Cấu hình chi tiết bộ phần thưởng

Khi chỉnh sửa phần thưởng của Top tháng hoặc Rank năm, cho phép admin thêm, sửa, xóa từng voucher trong bộ quà.

Mỗi voucher có các thông tin:

- Tên voucher.
- Loại giảm giá: số tiền cố định hoặc phần trăm.
- Giá trị giảm.
- Mức giảm tối đa nếu giảm theo phần trăm.
- Giá trị đơn hàng tối thiểu.
- Số lượng voucher cấp cho mỗi người.
- Phạm vi áp dụng.
- Điều kiện sử dụng.
- Thời hạn sử dụng tính từ ngày cấp thưởng.

Tận dụng module Voucher hiện tại của hệ thống.

Voucher thưởng giới thiệu bạn bè là voucher do sàn tài trợ, được cấp cho tài khoản đủ điều kiện, không phải voucher công khai để tất cả người dùng sử dụng.

Tự động tính tổng số voucher, tổng giá trị giảm tối đa của bộ quà và ngân sách tối đa đối với Top 50.

Không cho nhập tổng giá trị phần thưởng độc lập gây sai lệch với cấu hình voucher thực tế.

## 8. Quy trình cập nhật chính sách

Khi admin nhấn Cập nhật chính sách:

- Tự động sao chép cấu hình chính sách hiện tại sang phiên bản mới.
- Cho phép chỉnh sửa riêng chính sách tháng hoặc chính sách năm.
- Cho phép thay đổi phần thưởng, ngưỡng Rank và điều kiện hợp lệ.
- Hiển thị nội dung so sánh trước và sau khi thay đổi.
- Cho phép chọn thời điểm có hiệu lực.
- Nhập nội dung thông báo thay đổi chính sách.
- Cho phép lưu bản nháp hoặc công bố chính sách.

Chính sách thưởng tháng mới được áp dụng từ đầu tháng được lựa chọn.

Chính sách thưởng năm mới được áp dụng từ đầu năm được lựa chọn.

Không bắt buộc thay đổi cả chính sách tháng và năm cùng lúc.

Không ghi đè trực tiếp lên chính sách đang áp dụng.

Khi công bố chính sách mới, hệ thống phải gửi thông báo cho người dùng, bao gồm:

- Nội dung thay đổi.
- Phần thưởng hoặc điều kiện thay đổi.
- Ngày chính thức áp dụng.

Khi đến thời điểm hiệu lực, Backend tự động kích hoạt chính sách mới và gửi thông báo cập nhật.

Chính sách cũ vẫn được sử dụng để tổng kết những kỳ thuộc phạm vi hiệu lực của chính sách đó.

Quản lý các trạng thái:

- Bản nháp.
- Chờ áp dụng.
- Đang áp dụng.
- Đã thay thế.
- Đã hủy.

Lưu lịch sử phiên bản, người cập nhật, thời gian cập nhật và nội dung thay đổi.

## 9. Chuẩn hóa nghiệp vụ ghi nhận lượt giới thiệu

Một lượt giới thiệu chỉ được ghi nhận hợp lệ khi:

- Người được giới thiệu đăng ký tài khoản thông qua mã hoặc liên kết giới thiệu hợp lệ.
- Người được giới thiệu có đơn hàng đầu tiên đáp ứng điều kiện thành công.
- Đơn hàng đã giao thành công.
- Đã kết thúc thời gian bảo vệ 7 ngày.
- Không có khiếu nại, hoàn trả hoặc tranh chấp chưa được giải quyết.
- Đáp ứng các điều kiện chống gian lận của chính sách.

Không yêu cầu giá trị đơn hàng tối thiểu nếu chính sách hiện tại không có điều kiện này.

Nếu đơn hàng đầu tiên bị hủy hoặc hoàn trả toàn bộ, chưa ghi nhận lượt hợp lệ. Tiếp tục xét đơn hàng thành công đủ điều kiện tiếp theo.

Mỗi người được giới thiệu chỉ được tính tối đa một lượt hợp lệ.

Một lượt giới thiệu hợp lệ được cộng đồng thời vào:

- Thành tích xếp hạng tháng.
- Thành tích tích lũy Rank năm.

Sử dụng thời điểm chính thức đủ điều kiện hợp lệ để xác định kỳ ghi nhận, không sử dụng ngày đăng ký tài khoản.

Ví dụ: Người được giới thiệu đăng ký vào tháng 12/2026 nhưng đến tháng 01/2027 mới hoàn tất điều kiện thì lượt hợp lệ được tính vào tháng 01/2027 và năm 2027.

## 10. Cơ chế tự động vận hành Backend

Kiểm tra và triển khai Background Job hoặc Scheduler phù hợp với kiến trúc Backend hiện tại.

Các tác vụ tự động:

- Kiểm tra lượt giới thiệu đủ điều kiện.
- Ghi nhận lượt hợp lệ.
- Cập nhật dữ liệu xếp hạng.
- Xác định Rank năm.
- Tự động khởi tạo kỳ mới.
- Tổng kết Top 50 cuối tháng.
- Tổng kết Rank cuối năm.
- Cấp voucher thưởng.
- Kích hoạt chính sách mới.
- Gửi thông báo.
- Thử lại các tác vụ thất bại.

Sử dụng múi giờ Asia/Ho_Chi_Minh để xác định kỳ tháng và năm.

Khi tổng kết kỳ, lưu snapshot kết quả xếp hạng, Rank, phần thưởng và phiên bản chính sách.

Đảm bảo:

- Không ghi nhận trùng lượt giới thiệu.
- Không tạo trùng kỳ.
- Không tổng kết trùng.
- Không cấp trùng voucher.
- Không gửi trùng thông báo.
- Có transaction, unique constraint và cơ chế idempotency phù hợp.
- Có khả năng khôi phục và chạy bù khi server bị gián đoạn.
- Có quy tắc xử lý đồng hạng rõ ràng và nhất quán.
- Không cấp thưởng cho tài khoản không có lượt hợp lệ.

## 11. Kiểm tra và tái cấu trúc Database

Kiểm tra toàn bộ các bảng hiện tại liên quan đến Referral, Campaign, Ranking, Reward, Voucher, Policy và Notification.

Ưu tiên tận dụng các bảng đang có, không tạo thêm bảng trùng chức năng.

Database phải đáp ứng các nhóm dữ liệu:

- Phiên bản chính sách.
- Quy tắc thưởng tháng.
- Quy tắc Rank năm.
- Bộ voucher thưởng.
- Quan hệ giới thiệu.
- Lịch sử hoạt động giới thiệu.
- Dữ liệu IP và định danh thiết bị tại thời điểm đăng ký.
- Kỳ thống kê tháng và năm.
- Kết quả tổng kết.
- Lịch sử cấp thưởng.
- Lịch sử thông báo chính sách.

Nếu cần thay đổi schema, thực hiện migration an toàn và bảo toàn dữ liệu lịch sử.

Chuyển đổi cơ chế Campaign thủ công hiện tại sang Policy tự động.

Không xóa dữ liệu các chương trình cũ hoặc phần thưởng đã cấp. Chỉ loại bỏ các bảng, API và code không còn sử dụng sau khi đã kiểm tra đầy đủ dependency và migration dữ liệu.

## 12. Đồng bộ với giao diện người dùng

Sau khi sửa Backend và Admin, kiểm tra lại trang giới thiệu bạn bè bên người dùng.

Đảm bảo:

- Hiển thị đúng chính sách đang có hiệu lực.
- Hiển thị đúng số lượt giới thiệu hợp lệ.
- Hiển thị đúng vị trí xếp hạng tháng.
- Hiển thị đúng Rank và thành tích năm.
- Hiển thị đúng bảng xếp hạng.
- Nhận được thông báo thay đổi chính sách.
- Nhận được voucher khi hệ thống cấp thưởng.
- Không phụ thuộc vào việc admin tạo chương trình thủ công.

Không tự ý thay đổi thiết kế các trang người dùng ngoài phạm vi cần thiết để đồng bộ nghiệp vụ.

## 13. Yêu cầu chất lượng và kiểm thử

- Không sử dụng mock data hoặc hardcode chính sách.
- Không chỉ sửa giao diện mà bỏ qua Backend và Database.
- Tận dụng component và kiến trúc hiện tại.
- Có loading, empty state và error state đầy đủ.
- Không để giao diện loading vô hạn.
- Có phân trang phía server cho các bảng dữ liệu lớn.
- Kiểm tra phân quyền toàn bộ API Admin.
- Kiểm thử chuyển tháng, chuyển năm, đơn hàng bị hủy, hoàn hàng, khiếu nại, thay đổi chính sách, đồng hạng và cấp thưởng thất bại.
- Kiểm tra các trường hợp nhiều tiến trình xử lý đồng thời.
- Không làm ảnh hưởng đến module Affiliate sản phẩm và Tài trợ Affiliate.

Hãy thực hiện theo thứ tự:

1. Phân tích source code và nghiệp vụ hiện tại.
2. Xác định các thành phần cần giữ lại, chỉnh sửa và loại bỏ.
3. Tái cấu trúc Database và migration.
4. Sửa Backend, API và cơ chế tự động vận hành.
5. Thiết kế lại toàn bộ giao diện Admin theo yêu cầu.
6. Đồng bộ nghiệp vụ với giao diện người dùng.
7. Kiểm thử toàn bộ luồng hoạt động.
8. Báo cáo các file đã thay đổi, migration, API, Background Job và kết quả kiểm thử.

Mục tiêu cuối cùng: Admin chỉ quản lý chính sách, giám sát bảng xếp hạng, kiểm tra hoạt động giới thiệu của từng người và theo dõi trao thưởng. Toàn bộ quá trình vận hành hàng tháng và hàng năm phải được hệ thống tự động thực hiện.