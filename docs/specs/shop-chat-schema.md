# Thiết kế dữ liệu chat khách hàng – shop

**Trạng thái: người dùng đã duyệt schema sửa đổi ngày 2026-12-08 và cho phép triển khai toàn bộ tính năng.**

## Phạm vi và số bảng

Chỉ thêm hai bảng: `ChatConversations` và `ChatMessages`. Mỗi cặp khách hàng–shop có một cuộc trò chuyện. Ảnh, video và thẻ sản phẩm/đơn hàng nằm trong JSONB của bản ghi tin nhắn; không tạo bảng file đính kèm, thành viên hội thoại hoặc trạng thái đã đọc.

Tái sử dụng `Users`, `Accounts`, `Stores`, `Products`, `Orders` và `StoreSettings.AllowMessages`. Quyền trả lời phía shop dựa trên chủ shop hiện có (`Stores.OwnerAccountId`); chưa thiết kế thêm hệ thống nhân viên shop trong tính năng này.

## 1. ChatConversations

| Cột | PostgreSQL | Ý nghĩa |
| --- | --- | --- |
| Id | uuid, PK | Mã cuộc trò chuyện |
| BuyerUserId | uuid, FK Users.Id, NOT NULL | Khách hàng |
| StoreId | uuid, FK Stores.Id, NOT NULL | Shop |
| BuyerLastReadMessageId | uuid, FK ChatMessages.Id, NULL | Tin cuối khách đã đọc; NULL nếu chưa đọc |
| ShopLastReadMessageId | uuid, FK ChatMessages.Id, NULL | Tin cuối phía shop đã đọc; NULL nếu chưa đọc |
| CreatedAt | timestamptz, NOT NULL | Thời điểm tạo |

Ràng buộc và chỉ mục:

- `UNIQUE (BuyerUserId, StoreId)`: không tạo nhiều cuộc trò chuyện cho cùng một khách–shop.
- UNIQUE bên trên hỗ trợ tìm hội thoại của khách; thêm chỉ mục StoreId cho hộp thư shop.
- Tin cuối và thời gian hoạt động được lấy từ ChatMessages theo `CreatedAt DESC, Id DESC`, không lưu cột bản sao trong hội thoại. Hội thoại chưa có tin dùng CreatedAt của hội thoại để hiển thị thời gian.
- Hai FK mốc đọc là nullable; server kiểm tra tin được trỏ tới thuộc chính hội thoại này. Chỉ cập nhật sang tin mới hơn theo `(CreatedAt, Id)`.
- FK dùng RESTRICT; không xóa lịch sử chat theo thao tác xóa mềm người dùng/shop.
- Tin chưa đọc được đếm từ tin của **phía đối diện** mới hơn tin được trỏ bởi mốc đã đọc, so sánh `(CreatedAt, Id)`. Mốc NULL có nghĩa toàn bộ tin phía đối diện chưa đọc. Không đếm tin tự gửi.

## 2. ChatMessages

| Cột | PostgreSQL | Ý nghĩa |
| --- | --- | --- |
| Id | uuid, PK | Mã tin nhắn |
| ConversationId | uuid, FK ChatConversations.Id, NOT NULL | Thuộc cuộc trò chuyện nào |
| SenderAccountId | uuid, FK Accounts.Id, NOT NULL | Tài khoản thực sự gửi |
| SenderSide | varchar(10), NOT NULL | BUYER hoặc SHOP; server xác định theo quyền |
| ClientMessageId | uuid, NOT NULL | Mã yêu cầu gửi để chống trùng khi mất mạng/gửi lại |
| Text | text, NOT NULL, mặc định chuỗi rỗng | Nội dung chữ, giới hạn ban đầu 4.000 ký tự tại API |
| Data | jsonb, NOT NULL | Metadata đính kèm/thẻ nội dung; mặc định `{"version":1,"attachments":[],"context":null}` |
| CreatedAt | timestamptz, NOT NULL | Thời điểm server nhận tin |

Ràng buộc và chỉ mục:

- Chỉ mục `(ConversationId, CreatedAt DESC, Id DESC)` để lấy tin cuối, phân trang lịch sử và truy vấn tin mới. Có thể INCLUDE SenderSide để hỗ trợ đếm chưa đọc.
- `UNIQUE (ConversationId, SenderAccountId, ClientMessageId)` chống tạo hai tin cho một lần gửi. Gửi lại cùng mã nhưng khác nội dung phải báo xung đột.
- CHECK SenderSide thuộc BUYER/SHOP; Data là object và attachments là array.
- Tin phải có chữ, đính kèm hoặc context hợp lệ; không chấp nhận tin hoàn toàn rỗng.
- CreatedAt do server gán khi gửi, không nhận thời gian client để quyết định thứ tự. Sắp xếp chính theo CreatedAt, chỉ dùng Id làm khóa phụ khi thời gian trùng nhau; UUID không thay cho thời gian gửi.
- Không cấp số thứ tự tin hoặc cập nhật preview/thời gian hoạt động trong hội thoại khi gửi. Chống gửi trùng vẫn dùng ClientMessageId.
- Không thêm GIN index cho toàn bộ JSONB khi chưa có nhu cầu tìm theo metadata.

## Ví dụ Data của tin nhắn

```json
{
  "version": 1,
  "attachments": [
    {
      "id": "attachment-image-uuid",
      "type": "image",
      "url": "/api/chat/messages/message-uuid/attachments/attachment-image-uuid",
      "storageKey": "chat/conversation-uuid/image-asset",
      "mimeType": "image/webp",
      "fileName": "anh-san-pham.webp",
      "sizeBytes": 184320,
      "width": 1600,
      "height": 1200,
      "durationMs": null,
      "thumbnailUrl": null
    },
    {
      "id": "attachment-video-uuid",
      "type": "video",
      "url": "/api/chat/messages/message-uuid/attachments/attachment-video-uuid",
      "storageKey": "chat/conversation-uuid/video-asset",
      "mimeType": "video/mp4",
      "fileName": "video-san-pham.mp4",
      "sizeBytes": 5242880,
      "width": 1920,
      "height": 1080,
      "durationMs": 12000,
      "thumbnailUrl": "/api/chat/messages/message-uuid/attachments/attachment-video-uuid/thumbnail"
    }
  ],
  "context": {
    "type": "product",
    "id": "product-uuid",
    "snapshot": {
      "name": "Túi tote canvas",
      "imageUrl": "https://example.test/product.webp",
      "price": 159000,
      "currency": "VND"
    }
  }
}
```

- Attachment id và các giá trị `*-uuid` trong ví dụ là chỗ điền UUID thực.
- `context` có thể là `product`, `order` hoặc `voucher`, hoặc null. Server kiểm tra nội dung thuộc đúng shop và người xem được phép truy cập; snapshot lấy từ dữ liệu hệ thống, không tin tên/giá/trạng thái do client tự khai. Snapshot để giữ ngữ cảnh lúc gửi, không thay giá hoặc kết quả thanh toán hiện tại.
- File thật nằm ở kho media; PostgreSQL chỉ lưu chữ và metadata. URL tệp chat nên là URL ổn định có kiểm tra quyền; URL ký ngắn hạn tạo khi đọc, không lưu URL hết hạn trong JSON. storageKey là thông tin lưu trữ nội bộ, không cần trả ra giao diện.
- Metadata MIME/size/dimensions/duration phải được server hoặc dịch vụ lưu trữ xác nhận. Không dùng JSON để cho phép đính kèm URL/tệp bất kỳ của hội thoại khác.

## Quy tắc đọc/gửi và phân trang

- Quyền xem/gửi/đọc file luôn suy từ tài khoản đăng nhập và khách/chủ shop của hội thoại; không chỉ tin ConversationId hoặc SenderSide từ client.
- Client báo Id của tin thực sự đã hiển thị; server xác nhận cùng hội thoại, đọc CreatedAt trực tiếp từ DB và chỉ tiến mốc đọc theo `(CreatedAt, Id)`, không ghi lùi. Không dùng thời điểm mở màn hình để đánh dấu cả tin chưa tải là đã đọc.
- Trạng thái “đã xem” suy từ mốc đọc phía đối diện. Phía shop dùng chung một mốc đọc, không theo từng nhân viên.
- Lịch sử chat dùng cursor theo tin mốc, server tra cặp `(CreatedAt, Id)` để lấy trang trước/sau. Giới hạn số tin mỗi lần; không chỉ dùng timestamp đơn lẻ vì nhiều tin có thể trùng thời gian.
- Hộp thư truy vấn tin mới nhất của từng hội thoại bằng chỉ mục, sắp theo thời gian tin cuối và Id hội thoại, phân trang tại DB. Không tải toàn bộ tin nhắn rồi nhóm hoặc phân trang trên client.
- Luồng nhận tin mới phải xử lý tin gửi đồng thời: không coi UUID là thứ tự gửi tăng dần. Khi triển khai cần kiểm thử ranh giới trùng timestamp và việc tin đến muộn để không bỏ sót tin tại cursor/mốc đọc.
- Đang nhập, online/offline và trạng thái tệp đang tải là trạng thái tạm thời; không cần bảng riêng. Chưa chọn công nghệ realtime hoặc quy trình tải file trong bước duyệt schema này.

## Cần duyệt

1. Hai bảng trên, một hội thoại cho mỗi khách–shop.
2. Text ở cột riêng; ảnh/video và context ở Data JSONB trong tin nhắn.
3. Hai mốc khách/shop trỏ đến Id tin đã đọc; không có cột số thứ tự hoặc preview tin cuối. Chưa thêm thành viên nhóm hoặc mốc đọc cho từng nhân viên.

Sau khi được duyệt mới viết migration, API, tải media, cơ chế cập nhật tin và giao diện người mua/shop theo mẫu.
