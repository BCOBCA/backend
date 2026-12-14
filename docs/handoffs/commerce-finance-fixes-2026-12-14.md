# Handoff: sửa FIN-01 đến FIN-08

Phạm vi được người dùng duyệt: chỉ tám phát hiện trong `docs/audits/commerce-finance-review-2026-12-14.md`; giữ nguyên các thay đổi có sẵn trong workspace và các chính sách ngoài phạm vi.

## Hành vi đã thay đổi

- **FIN-01:** khoản rút đã có chứng từ thành công không được từ chối/release. APPROVED chưa rõ kết quả tiếp tục giữ tiền; chỉ release sau xác minh giao dịch chưa thực hiện hoặc thất bại. `ConfirmedByAccountId` hiện hữu xác định Admin phụ trách; Admin khác không lấy hướng dẫn chuyển khoản, tải chứng từ hay xử lý đồng thời khoản APPROVED đó. DTO `CanProcessPayout` điều khiển đúng các thao tác Admin.
- **FIN-02:** kiểm công nợ trước khi duyệt bắt đầu chuyển. Công nợ phát sinh sau đó không chặn ghi nhận khoản chuyển thành công đã có chứng từ; không xóa nợ, không trừ ví lần hai.
- **FIN-03:** theo lựa chọn rõ ràng của người dùng, thời gian hoàn toàn tự động từ **lần backend lưu chứng từ thành công đầu tiên**. Không có ô nhập/chọn thời gian hoặc timestamp trong request hoàn thành. `BankConfirmedAt` giữ nguyên khi thay ảnh; `ProofUploadedAt` là lần lưu ảnh mới nhất. Đây là thời điểm hệ thống nhận chứng từ, không giả định có nguồn giờ giao dịch trực tiếp từ ngân hàng. `ProcessedAt` là ngày ghi sổ tương ứng; nếu kỳ của mốc gốc đã khóa, ghi kỳ mở kèm `LATE_WITHDRAWAL_POSTED` tham chiếu mốc gốc. Không backfill các khoản đã hoàn tất.
- **FIN-04:** tổng COD đã nhận gồm cả nguồn theo đơn và nhận theo kỳ, không đếm hai lần.
- **FIN-05:** biểu đồ, chi tiết và export phản ánh khoản nhận/trả theo kỳ bằng các dòng riêng chưa phân bổ, không gán giả cho shop/vận đơn. Các dòng bù trừ cấp tài khoản tách phí phải trả và khoản GHN cần hoàn khi có điều chỉnh hóa đơn; không tạo ledger/cash movement mới.
- **FIN-06:** doanh thu dashboard dùng cùng nguồn phí đã quyết toán và giao dịch đảo phí như tài chính; giữ đúng kỳ sự kiện.
- **FIN-07:** giảm giá checkout mới làm tròn đến đồng theo quy tắc cash hiện có, midpoint AwayFromZero, không vượt subtotal/cap. Preview, phân bổ và checkout dùng cùng số tiền; không đổi precision phí/hoàn tiền hoặc snapshot đơn cũ.
- **FIN-08:** giữ ngày giao do GHN xác minh và mốc bảo vệ +168h; evidence và ghi nhận tài chính đến muộn được post vào kỳ mở qua `Order.DeliveryPostedAt`. Guard vẫn chặn sửa ngày giao, ngày lấy hàng và ngày posting đã có; replay không tạo khoản thu/quyết toán trùng.

## Migration và triển khai

`20261214035033_AddFinancialPostingDates` chỉ thêm hai cột nullable:

- `Orders.DeliveryPostedAt`.
- `AffiliateWithdrawals.BankConfirmedAt`.

Đã kiểm thử migration trên PostgreSQL cô lập localhost:55433; **chưa áp dụng vào database ứng dụng**, chưa gọi ngân hàng/GHN/PayOS thực, chưa cập nhật số dư hay dữ liệu lịch sử. Trước rollout phải backup và áp migration tương ứng. Rollback ứng dụng có thể giữ các cột additive; không chạy Down sau khi có dữ liệu mới nếu chưa lưu/đối soát các mốc thời gian cần bảo tồn.

Yêu cầu APPROVED lịch sử thiếu `ConfirmedByAccountId` được giữ để đối soát riêng, không tự nhận là chưa chi và không tự chuyển quyền/release. Chuyển khoản ngân hàng vẫn là quy trình thủ công có chứng từ và xác minh kết quả, chưa là tích hợp payout tự động.

## Kiểm chứng

- RED ban đầu: 26/27 ca mới thất bại trước sửa; một ca đối chứng đã đạt.
- RED quyền phụ trách: hai ca tái hiện Admin khác có thể release/xem hướng dẫn chuyển khi chưa có guard.
- GREEN nhóm liên quan trước điều chỉnh thời gian tự động: 92/92 đạt.
- Sau yêu cầu thời gian tự động: 23/23 ca thời gian, báo cáo và delivery đạt; 8/8 ca callback/polling bổ sung đạt, bao gồm giờ callback khác giờ GHN xác minh. Ca chênh giờ xác nhận cơ chế chuẩn hóa hiện hữu, không cần thay đổi logic đó.
- Admin: 156/156 test đạt; typecheck, ESLint và web export đạt. Kiểm tra riêng helper rút tiền tự động: 9/9 đạt.
- Full Backend cuối: **985 ca, 971 đạt, 14 lỗi, 0 skip**, chạy 37 phút 51 giây. So với baseline **945 ca, 931 đạt, 14 lỗi**, cả 40 ca mới đều đạt và không có tên test lỗi mới. Kết quả không phải toàn bộ suite xanh.
- 14 tên test còn lỗi trùng baseline: hai fixture schema cũ, bốn ca commission/affiliate legacy, một ca refund ví dùng bank code, hai ca qualification/referral và năm biến thể fixture late COD. Ba biến thể dùng giờ provider lịch sử đã vượt qua lỗi khóa kỳ FIN-08, nay dừng ở assertion giữ giờ callback đầu: fixture gửi COD thiếu ở lần đầu nên chưa lưu ngày giao, trong khi lần xác minh đủ COD có giờ mới. Giữ nguyên fixture/assertion ngoài phạm vi; các ca hồi quy mới dùng COD đầy đủ đã đạt.
- Trình duyệt trên API giả lập localhost: không nhập/chọn thời gian; không gửi timestamp từ client; chứng từ thành công chặn từ chối; quyền phụ trách và checkbox xác minh thất bại hoạt động; 320/768/1024/1440px không tràn trang; không lỗi/cảnh báo console.

Bằng chứng nằm trong `.local/commerce-finance-fix-results` (`finance-fixes-full.trx`, `full-comparison.json`), các log `.local/commerce-finance-*`, `commerce-finance-fix-ui-result.json` và ảnh desktop/mobile. Môi trường test dùng cluster riêng, không kiểm chứng độ bền sau mất điện hay giao dịch ngân hàng thật.

## Ngoài phạm vi giữ nguyên

Không sửa POL-01 phí rút, POL-02 qualification/referral, endpoint GHN sandbox, lỗi fixture schema/affiliate cũ, hoặc bộ lọc SHIPPING_QUOTES không nằm trong tám phát hiện. Không thêm dependency, không nâng phiên bản package, không refactor các module khác. Những ca lỗi có sẵn được so sánh riêng với baseline audit 945 ca, không bị skip hoặc đổi assertion để che lỗi.
