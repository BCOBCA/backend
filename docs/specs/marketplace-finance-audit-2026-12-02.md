# KIỂM TRA VÀ HOÀN THIỆN TOÀN BỘ NGHIỆP VỤ ĐƠN HÀNG, THANH TOÁN, HOÀN TIỀN VÀ DÒNG TIỀN TÀI CHÍNH

## 1. Mục tiêu

Hãy rà soát toàn bộ hệ thống thương mại điện tử hiện tại và kiểm tra tất cả các trường hợp có thể xảy ra trong vòng đời đơn hàng, từ khi khách đặt hàng đến khi hoàn tất toàn bộ nghĩa vụ tài chính giữa khách hàng, cửa hàng, sàn, đơn vị vận chuyển GHN, cổng thanh toán và người hưởng hoa hồng Affiliate.

Không chỉ kiểm tra luồng đặt hàng và giao hàng thành công mà phải kiểm tra đầy đủ các luồng ngoại lệ, hủy đơn, thanh toán thất bại, giao hàng thất bại, trả hàng, hoàn tiền, khiếu nại, công nợ và giao dịch phát sinh qua nhiều kỳ tài chính.

Mỗi trường hợp phải xác định được:

- Tiền hiện đang do bên nào giữ.
- Bên nào có nghĩa vụ thanh toán.
- Bên nào được hưởng tiền.
- Bên nào chịu chi phí.
- Số tiền cần cộng hoặc trừ.
- Thời điểm ghi nhận.
- Kỳ báo cáo tài chính.
- Chỉ số nào trên trang Tổng quan tài chính bị ảnh hưởng.
- Giao dịch nào cần tạo mới hoặc điều chỉnh.
- Điều kiện để kết thúc nghĩa vụ tài chính.

Không được bỏ qua các trường hợp ngoại lệ chỉ vì hiện tại giao diện chưa hỗ trợ hoặc ít xảy ra.

---

## 2. Các nguyên tắc nghiệp vụ đã thống nhất

Áp dụng các nguyên tắc sau trong quá trình kiểm tra và sửa hệ thống:

1. Thanh toán online được ghi nhận khi khách thanh toán thành công.
2. Thanh toán COD được ghi nhận khi GHN thực tế thu hộ thành công.
3. Phí sàn được ghi nhận khi giao hàng thành công và đủ điều kiện hưởng phí theo quy tắc quản trị.
4. Voucher sàn và voucher shop phải được quản lý độc lập theo nguồn tài trợ.
5. Phí vận chuyển được ghi nhận khi thực tế phát sinh nghĩa vụ thanh toán, kể cả đơn giao thất bại.
6. Hoa hồng Affiliate được ghi nhận khi đủ điều kiện hưởng.
7. Sau 7 ngày kể từ khi giao thành công, tự động quyết toán tiền vào ví shop nếu không có tranh chấp hoặc yêu cầu hoàn trả chưa xử lý.
8. Đơn COD vẫn được quyết toán vào ví shop sau 7 ngày dù GHN chưa chuyển tiền về sàn.
9. GHN chuyển toàn bộ tiền COD thu hộ về sàn theo kỳ; sàn thanh toán phí vận chuyển cho GHN theo kỳ.
10. Dòng tiền thực tế chỉ ghi nhận khi tiền thực sự vào hoặc ra khỏi phạm vi tài khoản tài chính của sàn.
11. Không xóa lịch sử thanh toán, doanh thu, chi phí hoặc giao dịch đã phát sinh khi đơn hàng thay đổi trạng thái.
12. Mọi khoản hoàn tiền và điều chỉnh phải có giao dịch riêng, liên kết với giao dịch ban đầu.
13. Không sử dụng duy nhất ngày tạo đơn hàng để tính toàn bộ số liệu tài chính.
14. Không cộng lại doanh thu hoặc chi phí khi quyết toán ví, đối soát hoặc thực hiện thanh toán.
15. Không mặc định số liệu quản trị là số liệu kê khai thuế chính thức.

---

## 3. Kiểm tra toàn bộ vòng đời đơn hàng

Kiểm tra đầy đủ các giai đoạn:

- Khách tạo đơn hàng.
- Chờ thanh toán.
- Thanh toán thành công hoặc thất bại.
- Chờ shop xác nhận.
- Shop xác nhận hoặc từ chối.
- Chuẩn bị hàng.
- Tạo vận đơn.
- GHN lấy hàng.
- Đang vận chuyển.
- Giao hàng thất bại.
- Giao hàng lại.
- Giao hàng thành công.
- Thu hộ COD.
- Chờ hết thời hạn 7 ngày.
- Yêu cầu trả hàng hoặc khiếu nại.
- Quyết toán vào ví shop.
- Shop yêu cầu rút tiền.
- Sàn chi trả cho shop.
- GHN chuyển COD về sàn.
- Sàn thanh toán phí GHN.
- Hoàn tiền hoặc điều chỉnh sau quyết toán.

Không gộp trạng thái đơn hàng, trạng thái thanh toán, trạng thái vận chuyển, trạng thái hoàn tiền và trạng thái quyết toán thành một trạng thái duy nhất.

Một đơn hàng đã hủy không đồng nghĩa với việc đã hoàn tiền.

Một đơn hàng đã giao thành công không đồng nghĩa với việc GHN đã chuyển COD về sàn.

Một yêu cầu rút tiền đã được duyệt không đồng nghĩa với việc tiền đã được chuyển khoản thành công.

---

## 4. Kiểm tra đầy đủ các trường hợp thanh toán online

| Mã | Trường hợp cần kiểm tra |
|---|---|
| ON01 | Khách đặt hàng nhưng chưa thanh toán |
| ON02 | Khách chủ động hủy khi chưa thanh toán |
| ON03 | Đơn tự động hủy do hết thời gian thanh toán |
| ON04 | Thanh toán thất bại |
| ON05 | Thanh toán đang xử lý, chưa xác định kết quả |
| ON06 | Thanh toán thất bại rồi thanh toán lại thành công |
| ON07 | Khách thanh toán thành công nhưng hệ thống chưa cập nhật |
| ON08 | Webhook thanh toán được gửi nhiều lần |
| ON09 | Khách vô tình thanh toán nhiều lần cho cùng một đơn |
| ON10 | Khách thanh toán thiếu hoặc thừa số tiền |
| ON11 | Thanh toán thành công sau khi đơn đã hết hạn hoặc bị hủy |
| ON12 | Thanh toán thành công nhưng cổng thanh toán chưa chuyển tiền về sàn |
| ON13 | Cổng thanh toán chuyển tiền về sau khi trừ phí |
| ON14 | Khách thanh toán thành công rồi hủy trước khi shop xác nhận |
| ON15 | Shop từ chối đơn đã thanh toán |
| ON16 | Shop xác nhận nhưng khách yêu cầu hủy |
| ON17 | Shop hủy do hết hàng |
| ON18 | Sàn hủy đơn do vi phạm hoặc lỗi hệ thống |
| ON19 | Hủy sau khi tạo vận đơn nhưng GHN chưa lấy hàng |
| ON20 | Hủy sau khi GHN đã lấy hàng |
| ON21 | Khách từ chối nhận hàng dù đã thanh toán |
| ON22 | Giao hàng thất bại và hoàn hàng về shop |
| ON23 | Hàng bị thất lạc hoặc hư hỏng trong quá trình vận chuyển |
| ON24 | Giao hàng thành công bình thường |
| ON25 | Thanh toán kỳ trước, giao thành công kỳ sau |
| ON26 | Thanh toán kỳ trước, hủy và hoàn tiền kỳ sau |
| ON27 | Đơn có nhiều sản phẩm nhưng chỉ hủy một phần |
| ON28 | Một lần thanh toán cho nhiều shop, chỉ một shop hủy |
| ON29 | Cổng thanh toán đảo ngược giao dịch hoặc phát sinh tranh chấp thanh toán |
| ON30 | Thanh toán thành công nhưng phát sinh lỗi khi tạo đơn hàng |

### Quy tắc xử lý đơn online bị hủy

Khi khách đã thanh toán thành công:

- Ghi nhận thanh toán online theo ngày thanh toán.
- Không xóa giao dịch thanh toán nếu đơn bị hủy.
- Nếu đơn chưa giao thành công thì không ghi nhận phí sàn, voucher sàn và hoa hồng chính thức, trừ khi có nghĩa vụ thực tế khác theo chính sách.
- Không cộng tiền vào ví shop.
- Tạo khoản tiền phải hoàn cho khách.
- Theo dõi trạng thái hoàn tiền độc lập với trạng thái hủy đơn.
- Chỉ ghi nhận dòng tiền ra khi tiền thực tế được hoàn.
- Ghi nhận phí vận chuyển nếu đã phát sinh.
- Ghi nhận phí cổng thanh toán không được hoàn lại nếu có.
- Nếu tiền chưa về sàn mà cổng thanh toán trực tiếp hoàn cho khách thì xử lý khoản phải thu từ cổng thanh toán, không tạo dòng tiền ngân hàng giả.

Ví dụ:

Khách thanh toán 500.000đ ngày 29/11, hủy đơn ngày 30/11, hoàn tiền thành công ngày 02/12.

Tháng 11:

- Thanh toán online: +500.000đ.
- Dòng tiền vào: +500.000đ nếu sàn đã thực nhận.
- Phí sàn: 0đ.
- Tiền phải hoàn cuối kỳ: 500.000đ.

Tháng 12:

- Thanh toán online: Không cộng lại.
- Dòng tiền ra: +500.000đ nếu sàn thực tế chi trả.
- Giảm khoản tiền phải hoàn: 500.000đ.
- Phí sàn: 0đ.

Không sửa ngược số liệu thanh toán tháng 11 thành 0đ.

---

## 5. Kiểm tra đầy đủ các trường hợp thanh toán COD

| Mã | Trường hợp cần kiểm tra |
|---|---|
| COD01 | Khách đặt hàng COD nhưng chưa xác nhận |
| COD02 | Khách hủy trước khi shop xác nhận |
| COD03 | Shop từ chối hoặc hủy đơn |
| COD04 | Sàn hủy đơn |
| COD05 | Hủy trước khi tạo vận đơn |
| COD06 | Hủy sau khi tạo vận đơn |
| COD07 | Hủy sau khi GHN lấy hàng |
| COD08 | GHN giao hàng lần đầu thất bại |
| COD09 | GHN giao lại thành công |
| COD10 | Khách không nghe máy hoặc không có mặt |
| COD11 | Khách từ chối nhận hàng |
| COD12 | Giao thất bại và hoàn hàng về shop |
| COD13 | Giao thất bại nhưng phát sinh phí giao và phí hoàn |
| COD14 | Hàng thất lạc hoặc hư hỏng |
| COD15 | GHN giao thành công và thu COD |
| COD16 | GHN báo giao thành công nhưng chưa xác nhận thu COD |
| COD17 | GHN thu COD sai số tiền |
| COD18 | Webhook giao thành công gửi nhiều lần |
| COD19 | Đơn đặt kỳ trước, giao thành công kỳ sau |
| COD20 | GHN thu COD nhưng chưa chuyển về sàn |
| COD21 | GHN chuyển COD về sàn khác kỳ |
| COD22 | GHN chuyển COD thiếu hoặc thừa |
| COD23 | GHN chuyển tiền nhiều đơn trong một giao dịch |
| COD24 | Sau 7 ngày GHN chưa chuyển COD nhưng shop đủ điều kiện quyết toán |
| COD25 | Shop rút tiền trước khi GHN chuyển COD về |
| COD26 | Khách trả hàng sau khi GHN đã thu COD |
| COD27 | Khách trả hàng khi GHN chưa chuyển COD về |
| COD28 | Khách trả hàng sau khi sàn đã nhận COD |
| COD29 | GHN điều chỉnh hoặc đảo ngược số liệu thu hộ |
| COD30 | GHN thực hiện bù trừ COD và phí vận chuyển ngoài dự kiến |

### Quy tắc xử lý COD chưa thu tiền

Nếu đơn bị hủy hoặc giao thất bại và chưa thu COD:

- Thanh toán COD: 0đ.
- COD GHN phải chuyển: 0đ.
- Phí sàn: 0đ.
- Voucher sàn: 0đ nếu chưa phát sinh nghĩa vụ tài trợ.
- Hoa hồng Affiliate: 0đ.
- Tiền chờ quyết toán shop: 0đ.
- Dòng tiền vào: 0đ.

Tuy nhiên, vẫn phải ghi nhận phí giao hàng, phí hoàn hàng và phụ phí nếu thực tế phát sinh.

### Quy tắc xử lý COD đã thu tiền

Khi GHN thực tế thu COD:

- Ghi nhận thanh toán COD.
- Ghi nhận khoản phải thu từ GHN.
- Ghi nhận phí sàn và voucher nếu đơn đáp ứng điều kiện.
- Ghi nhận tiền chờ quyết toán cho shop.
- Chưa ghi nhận dòng tiền vào nếu GHN chưa chuyển tiền.

Khi GHN chuyển COD:

- Giảm khoản phải thu từ GHN.
- Tăng dòng tiền thực tế vào.
- Không cộng lại thanh toán COD hoặc phí sàn.

---

## 6. Kiểm tra các trường hợp hủy đơn theo giai đoạn

Phải xây dựng ma trận xử lý hủy đơn dựa trên thời điểm hủy, phương thức thanh toán, trạng thái vận chuyển và bên chịu trách nhiệm.

| Thời điểm hủy | Online đã thanh toán | COD chưa thu |
|---|---|---|
| Trước khi shop xác nhận | Tạo nghĩa vụ hoàn tiền | Không hoàn tiền |
| Sau khi shop xác nhận | Tạo nghĩa vụ hoàn tiền nếu hủy được chấp thuận | Không hoàn tiền |
| Đã tạo vận đơn | Hoàn tiền và kiểm tra phí phát sinh | Kiểm tra phí phát sinh |
| GHN đã lấy hàng | Xử lý thu hồi hàng, hoàn tiền và phí | Xử lý thu hồi hàng và phí |
| Đang giao hàng | Xử lý hoàn hàng theo chính sách | Xử lý hoàn hàng theo chính sách |
| Giao hàng thất bại | Hoàn tiền theo kết quả xử lý | Không hoàn tiền nếu chưa thu |
| Đã giao thành công | Chuyển sang nghiệp vụ trả hàng, hoàn tiền | Chuyển sang nghiệp vụ trả hàng, hoàn tiền |
| Đã quyết toán shop | Hoàn tiền và thu hồi khoản đã quyết toán nếu hợp lệ | Hoàn tiền và thu hồi khoản đã quyết toán nếu hợp lệ |

Kiểm tra riêng bên yêu cầu hoặc gây ra việc hủy:

- Khách hàng.
- Cửa hàng.
- Sàn.
- GHN.
- Cổng thanh toán.
- Lỗi hệ thống.

Không mặc định mọi khoản phí phát sinh khi hủy đều do sàn chịu.

Phải xác định bên chịu phí dựa trên chính sách đã được cấu hình hoặc thỏa thuận hiện tại.

Nếu chưa có chính sách xác định bên chịu phí thì báo cáo để người quản lý xác nhận, không tự đặt ra quy tắc.

---

## 7. Kiểm tra toàn bộ nghiệp vụ trả hàng và hoàn tiền

| Mã | Trường hợp cần kiểm tra |
|---|---|
| RF01 | Hoàn tiền toàn bộ trước khi giao hàng |
| RF02 | Hoàn tiền một phần trước khi giao hàng |
| RF03 | Trả hàng toàn bộ trong 7 ngày |
| RF04 | Trả một sản phẩm trong đơn nhiều sản phẩm |
| RF05 | Trả một phần số lượng của cùng sản phẩm |
| RF06 | Trả một phần giá trị đơn hàng |
| RF07 | Hoàn tiền không yêu cầu trả hàng |
| RF08 | Đổi hàng không phát sinh hoàn tiền |
| RF09 | Đổi hàng có phát sinh chênh lệch tiền |
| RF10 | Khách gửi yêu cầu nhưng sau đó hủy yêu cầu |
| RF11 | Shop hoặc sàn từ chối yêu cầu hoàn tiền |
| RF12 | Yêu cầu được duyệt nhưng khách chưa gửi hàng |
| RF13 | Hàng hoàn đang vận chuyển |
| RF14 | Hàng hoàn giao thất bại |
| RF15 | Hàng hoàn bị thất lạc |
| RF16 | Shop xác nhận đã nhận hàng hoàn |
| RF17 | Phát sinh tranh chấp về tình trạng hàng hoàn |
| RF18 | Hoàn tiền đã được duyệt nhưng chưa chuyển tiền |
| RF19 | Hoàn tiền đang xử lý |
| RF20 | Hoàn tiền thành công |
| RF21 | Hoàn tiền thất bại |
| RF22 | Hoàn tiền thất bại rồi thực hiện lại |
| RF23 | Webhook hoàn tiền gửi nhiều lần |
| RF24 | Hoàn tiền nhiều lần cho cùng một đơn |
| RF25 | Hoàn tiền vượt số tiền được phép hoàn |
| RF26 | Hoàn tiền sau khi đã quyết toán vào ví shop |
| RF27 | Hoàn tiền sau khi shop đã rút tiền |
| RF28 | Hoàn tiền khi số dư ví shop không đủ |
| RF29 | Hoàn tiền khác kỳ với kỳ ghi nhận phí sàn |
| RF30 | Hoàn tiền COD khi GHN chưa chuyển tiền |
| RF31 | Hoàn tiền COD khi GHN đã chuyển tiền |
| RF32 | Hoàn tiền khi đơn sử dụng voucher shop |
| RF33 | Hoàn tiền khi đơn sử dụng voucher sàn |
| RF34 | Hoàn tiền khi đơn sử dụng cả hai voucher |
| RF35 | Hoàn tiền khi Affiliate đã được cộng hoa hồng |
| RF36 | Hoàn tiền khi Affiliate đã rút hoa hồng |
| RF37 | Hoàn tiền có phí vận chuyển do khách chịu |
| RF38 | Hoàn tiền có phí vận chuyển do shop chịu |
| RF39 | Hoàn tiền có phí vận chuyển do sàn chịu |
| RF40 | Hoàn tiền phát sinh sau khi kỳ tài chính đã được chốt |

### 7.1. Khi khách mới yêu cầu trả hàng

- Tạo yêu cầu trả hàng hoặc hoàn tiền.
- Tạm giữ khoản tiền liên quan đến phần hàng đang tranh chấp.
- Không tự động ghi nhận dòng tiền ra.
- Không tự động giảm phí sàn.
- Không tự động giảm voucher sàn.
- Không tự động hoàn tiền khi chưa đủ điều kiện.

### 7.2. Khi yêu cầu được chấp thuận và đủ điều kiện hoàn tiền

- Xác định chính xác số tiền khách được hoàn.
- Xác định phần tiền shop phải hoàn trả.
- Xác định phí sàn cần điều chỉnh.
- Xác định voucher sàn cần điều chỉnh.
- Xác định hoa hồng Affiliate cần điều chỉnh hoặc thu hồi.
- Xác định phí giao hàng và hoàn hàng.
- Xác định bên chịu từng khoản phí.
- Tạo nghĩa vụ hoàn tiền.
- Điều chỉnh khoản phải trả cho shop.
- Tạo lịch sử giao dịch điều chỉnh.

Không ghi nhận dòng tiền ra chỉ vì admin đã duyệt yêu cầu hoàn tiền.

### 7.3. Khi hoàn tiền thành công

- Hoàn tất nghĩa vụ hoàn tiền tương ứng.
- Ghi nhận dòng tiền ra nếu sàn thực tế chi tiền.
- Lưu mã giao dịch hoàn tiền.
- Lưu thời điểm hoàn tiền.
- Liên kết với giao dịch thanh toán ban đầu.
- Cập nhật tổng số tiền đã hoàn và số tiền còn có thể hoàn.

### 7.4. Khi hoàn tiền thất bại

- Không ghi nhận dòng tiền ra thành công.
- Không đánh dấu đã hoàn tiền.
- Giữ nghĩa vụ hoàn tiền chưa xử lý.
- Cho phép thực hiện lại an toàn.
- Không tạo khoản điều chỉnh doanh thu hoặc công nợ trùng lặp.

---

## 8. Kiểm tra cách phân bổ tiền khi sử dụng voucher

Phải kiểm tra tối thiểu bốn trường hợp:

1. Không sử dụng voucher.
2. Chỉ sử dụng voucher shop.
3. Chỉ sử dụng voucher sàn.
4. Sử dụng đồng thời voucher shop và voucher sàn.

Ví dụ đơn hàng:

- Giá sản phẩm: 1.000.000đ.
- Voucher shop: 100.000đ.
- Voucher sàn: 50.000đ.
- Khách thực tế thanh toán: 850.000đ.
- Phí sàn giả định: 90.000đ.
- Phí vận chuyển sàn chịu: 30.000đ.
- Hoa hồng Affiliate sàn chịu: 20.000đ.

Kết quả:

- Giá trị hàng hóa sau voucher shop: 900.000đ.
- Tiền shop được hưởng: 810.000đ.
- Phí sàn: 90.000đ.
- Voucher sàn tài trợ: 50.000đ.
- Tổng chi phí sàn trong ví dụ: 100.000đ.

Voucher sàn không được trừ trực tiếp vào chỉ số phí sàn.

Nếu khách trả toàn bộ đơn và được hoàn đủ tiền:

- Hoàn khách: 850.000đ.
- Điều chỉnh phí sàn: -90.000đ nếu chính sách cho phép hoàn toàn bộ phí.
- Điều chỉnh voucher sàn: -50.000đ nếu nghĩa vụ tài trợ được hủy.
- Điều chỉnh khoản shop được hưởng: -810.000đ.
- Điều chỉnh Affiliate nếu đủ điều kiện thu hồi.
- Giữ nguyên phí vận chuyển thực tế đã phát sinh.
- Ghi nhận thêm phí hoàn hàng nếu có.

Nếu khách chỉ trả một phần đơn hàng thì phải phân bổ theo từng sản phẩm và số lượng thực tế.

Không lấy tỷ lệ tùy ý hoặc tính lại voucher theo cấu hình hiện tại.

Phải sử dụng thông tin phân bổ voucher, giá bán và phí đã lưu tại thời điểm đặt hàng.

Kiểm tra riêng các trường hợp voucher có mức giảm tối đa, giá trị đơn tối thiểu, làm tròn tiền và điều kiện hoàn lại voucher sau khi hủy đơn.

---

## 9. Kiểm tra nghiệp vụ vận chuyển và phí GHN

Phải kiểm tra đầy đủ:

- Tạo vận đơn nhưng chưa phát sinh phí.
- Hủy vận đơn trước khi lấy hàng.
- Hủy vận đơn sau khi lấy hàng.
- Giao hàng thành công.
- Giao hàng thất bại.
- Giao hàng nhiều lần.
- Hoàn hàng về shop.
- Phí giao hàng.
- Phí hoàn hàng.
- Phụ phí vận chuyển.
- Thay đổi phí do khối lượng thực tế.
- GHN điều chỉnh phí sau đối soát.
- Một đơn hàng có nhiều vận đơn.
- Hủy vận đơn cũ và tạo vận đơn mới.
- Vận đơn giao thất bại nhưng vẫn phát sinh phí.
- GHN miễn hoặc hoàn lại phí.
- GHN bồi thường hàng thất lạc hoặc hư hỏng.
- Phí do sàn chịu.
- Phí do shop chịu.
- Phí do khách chịu.
- Phí được phân bổ cho nhiều bên.

Phân biệt rõ:

**Tổng phí vận chuyển GHN:** Tổng nghĩa vụ phí vận chuyển thực tế phải trả GHN.

**Vận chuyển sàn chịu:** Phần chi phí vận chuyển cuối cùng thuộc trách nhiệm của sàn.

Hai số liệu này không nhất thiết bằng nhau.

Không cộng phí vận chuyển hai lần khi vừa phát sinh phí vừa thanh toán GHN.

Nếu GHN phát sinh khoản bồi thường thì ghi nhận theo đúng bản chất khoản bồi thường, không tự động tính thành phí sàn hoặc doanh thu bán hàng.

---

## 10. Kiểm tra nghiệp vụ quyết toán 7 ngày và ví shop

Kiểm tra tất cả các trường hợp:

- Đơn giao thành công chưa đủ 7 ngày.
- Đơn vừa đủ 7 ngày.
- Đơn đã quá 7 ngày nhưng background job chưa chạy.
- Đơn có khiếu nại trước khi hết 7 ngày.
- Đơn có yêu cầu trả hàng đúng thời điểm background job chạy.
- Khiếu nại được giải quyết theo hướng không hoàn tiền.
- Khiếu nại được giải quyết theo hướng hoàn toàn bộ.
- Khiếu nại được giải quyết theo hướng hoàn một phần.
- Đơn COD chưa được GHN chuyển tiền.
- Đơn online chưa được cổng thanh toán chuyển tiền.
- Background job chạy nhiều lần.
- Nhiều tiến trình quyết toán cùng một đơn.
- Đã quyết toán một phần.
- Đã quyết toán toàn bộ.
- Đã quyết toán nhưng phát sinh hoàn tiền sau đó.

Đảm bảo không cộng tiền hai lần vào ví shop.

Nếu yêu cầu trả hàng hoặc khiếu nại chỉ liên quan đến một phần đơn hàng thì xác định rõ phần tiền cần tạm giữ và phần đủ điều kiện quyết toán theo chính sách.

Đối với đơn COD, không lấy điều kiện GHN đã chuyển tiền làm điều kiện bắt buộc để cộng tiền vào ví shop sau 7 ngày.

Tuy nhiên, phải theo dõi nghĩa vụ phải thu từ GHN và rủi ro thiếu nguồn tiền thực tế khi shop yêu cầu rút.

Việc cộng tiền vào ví shop chỉ là thay đổi nghĩa vụ tài chính nội bộ, không phải dòng tiền thực chi.

---

## 11. Kiểm tra nghiệp vụ rút tiền và công nợ

Kiểm tra:

- Shop gửi yêu cầu rút tiền.
- Shop gửi nhiều yêu cầu rút đồng thời.
- Số dư khả dụng không đủ.
- Yêu cầu đang chờ duyệt.
- Admin duyệt nhưng chưa chuyển tiền.
- Admin từ chối.
- Shop hủy yêu cầu nếu được phép.
- Chuyển khoản đang xử lý.
- Chuyển khoản thành công.
- Chuyển khoản thất bại.
- Chuyển khoản thành công nhưng hệ thống chưa cập nhật.
- Chuyển khoản bị ngân hàng hoàn trả.
- Xử lý lại yêu cầu rút tiền.
- Shop phát sinh công nợ khi đang có yêu cầu rút.
- Shop đã rút hết tiền nhưng phát sinh hoàn hàng.
- Thu hồi công nợ từ ví.
- Cấn trừ công nợ vào đơn hàng sau.
- Shop trực tiếp thanh toán công nợ cho sàn.
- Shop ngừng hoạt động nhưng vẫn còn công nợ.

Không cho phép số tiền rút vượt quá số dư hợp lệ.

Không cộng dòng tiền ra khi mới gửi hoặc duyệt yêu cầu rút.

Khi thu hồi công nợ bằng cách cấn trừ ví hoặc tiền quyết toán tương lai thì không ghi nhận dòng tiền vào.

Chỉ ghi nhận dòng tiền vào khi sàn thực tế nhận được tiền thu hồi.

Không tính tiền thu hồi công nợ thành doanh thu phí sàn mới.

---

## 12. Kiểm tra nghiệp vụ Affiliate

Phải kiểm tra:

- Đơn có liên kết Affiliate nhưng chưa thanh toán.
- Đơn đã thanh toán nhưng bị hủy.
- Đơn giao thất bại.
- Đơn giao thành công.
- Đơn chưa đủ điều kiện hưởng hoa hồng.
- Đơn đủ điều kiện hưởng hoa hồng.
- Đơn hoàn tiền toàn bộ.
- Đơn hoàn tiền một phần.
- Hoa hồng đã ghi nhận nhưng chưa cộng ví.
- Hoa hồng đã cộng ví nhưng chưa rút.
- Hoa hồng đã được chi trả.
- Thu hồi hoa hồng.
- Công nợ Affiliate khi không đủ số dư thu hồi.
- Thay đổi tỷ lệ hoa hồng sau khi đơn được tạo.
- Một đơn có nhiều sản phẩm với mức hoa hồng khác nhau.
- Đơn sử dụng voucher shop và voucher sàn.

Phân biệt hoa hồng dự kiến, hoa hồng đã phát sinh nghĩa vụ, hoa hồng đã cộng ví và hoa hồng đã thực chi.

Không tính chi phí Affiliate nhiều lần ở các giai đoạn khác nhau.

---

## 13. Kiểm tra các đơn hàng phức tạp

Không chỉ kiểm tra đơn hàng có một sản phẩm và một shop.

Phải kiểm tra:

- Một lần đặt hàng có nhiều cửa hàng.
- Một giao dịch online thanh toán cho nhiều đơn con.
- Một shop hủy đơn nhưng các shop khác tiếp tục giao.
- Một shop giao thành công, shop khác giao thất bại.
- Một đơn có nhiều sản phẩm và nhiều phân loại.
- Một sản phẩm có số lượng lớn hơn một.
- Một đơn giao thành nhiều đợt.
- Một đơn có nhiều vận đơn.
- Một đơn có nhiều khoản hoàn tiền.
- Một voucher sàn được phân bổ cho nhiều shop.
- Các voucher shop độc lập trong cùng lần thanh toán.
- Hoàn một sản phẩm nhưng các sản phẩm khác vẫn giữ nguyên.
- Các đơn con được giao thành công ở những tháng khác nhau.
- Đơn con được quyết toán vào ví ở những thời điểm khác nhau.

Không cộng toàn bộ giá trị giao dịch thanh toán cho từng đơn con.

Tổng tiền phân bổ cho các đơn con phải khớp với tổng số tiền giao dịch gốc.

Mỗi sản phẩm, đơn con và vận đơn phải có khả năng truy xuất khoản tiền liên quan.

---

## 14. Chuẩn hóa các chỉ số trên trang Tổng quan tài chính

Giữ nguyên bố cục và các nhóm thông tin hiện tại.

| Chỉ số | Quy tắc ghi nhận |
|---|---|
| Tổng tiền khách thanh toán | Tổng online thành công và COD đã thu trong kỳ |
| Thanh toán online | Ngày khách thanh toán thành công |
| Thanh toán COD | Ngày GHN thu hộ thành công |
| Tổng phí sàn ghi nhận | Ngày giao thành công đủ điều kiện, sau các điều chỉnh |
| Tổng chi phí sàn | Tổng chi phí thuộc phạm vi báo cáo, sau điều chỉnh |
| Voucher sàn tài trợ | Ngày phát sinh nghĩa vụ tài trợ, sau điều chỉnh |
| Vận chuyển sàn chịu | Ngày phát sinh chi phí thực tế do sàn chịu |
| Hoa hồng Affiliate | Ngày đủ điều kiện hưởng, sau điều chỉnh |
| Tổng COD trong kỳ | Ngày GHN thu hộ thành công |
| Tổng phí vận chuyển trong kỳ | Ngày phát sinh nghĩa vụ phí GHN |
| Tiền chờ quyết toán shop | Khoản shop được hưởng nhưng chưa cộng ví |
| Tiền đang yêu cầu rút | Khoản yêu cầu rút còn hiệu lực, chưa chi trả |
| Tổng tiền vào | Ngày thực nhận tiền |
| Tổng tiền ra | Ngày thực chi tiền |
| Chênh lệch | Tổng tiền vào trừ tổng tiền ra |
| COD chưa chuyển về | Tổng khoản GHN còn phải chuyển |
| Phí vận chuyển còn phải trả | Tổng nghĩa vụ phí GHN chưa thanh toán |

Tổng tiền khách thanh toán là chỉ số thanh toán gộp, chưa trừ các khoản hoàn tiền.

Trong trang chi tiết phải truy xuất được:

- Tổng thanh toán gộp.
- Tổng hoàn tiền thành công.
- Giá trị thanh toán sau hoàn tiền.

Không nhất thiết bổ sung các card này lên trang tổng quan.

Các khoản điều chỉnh doanh thu hoặc chi phí có thể khiến số liệu ròng của một kỳ bị âm. Không tự động đưa về 0 để làm đẹp số liệu.

---

## 15. Ma trận ảnh hưởng tài chính bắt buộc

Xây dựng ma trận nghiệp vụ tương ứng với từng sự kiện.

| Sự kiện | Ảnh hưởng tài chính |
|---|---|
| Tạo đơn chưa thanh toán | Không ghi nhận tiền thanh toán |
| Online thành công | Tăng thanh toán online |
| Tiền online thực về sàn | Tăng dòng tiền vào |
| GHN thu COD | Tăng thanh toán COD và khoản phải thu GHN |
| Giao thành công | Ghi nhận phí sàn, voucher và khoản phải trả shop đủ điều kiện |
| Phát sinh phí vận chuyển | Tăng phí GHN và phần chi phí sàn chịu |
| Affiliate đủ điều kiện | Ghi nhận chi phí hoa hồng |
| Hủy online đã thanh toán | Tạo nghĩa vụ hoàn tiền |
| Hủy COD chưa thu | Không ghi nhận tiền COD |
| Giao thất bại | Ghi nhận phí vận chuyển nếu phát sinh |
| Khách yêu cầu trả hàng | Tạm giữ khoản tiền liên quan |
| Chấp thuận hoàn trả | Điều chỉnh các nghĩa vụ và khoản phí liên quan |
| Hoàn tiền thực tế | Giảm nghĩa vụ hoàn tiền và ghi nhận dòng tiền ra nếu sàn thực chi |
| Hết 7 ngày | Chuyển tiền chờ quyết toán sang ví shop |
| Shop yêu cầu rút | Khóa tiền và tăng khoản chờ rút |
| Shop rút thành công | Giảm khoản chờ rút và tăng dòng tiền ra |
| GHN chuyển COD | Giảm khoản phải thu và tăng dòng tiền vào |
| Sàn thanh toán GHN | Giảm khoản phải trả và tăng dòng tiền ra |
| Cấn trừ công nợ | Điều chỉnh nghĩa vụ nội bộ, không tạo dòng tiền |
| Thu hồi công nợ bằng tiền | Giảm công nợ và tăng dòng tiền vào |

Mỗi sự kiện phải có điều kiện ghi nhận rõ ràng, cơ chế chống trùng và khả năng truy xuất giao dịch gốc.

---

## 16. Kiểm tra số liệu phát sinh qua nhiều tháng

Phải kiểm thử các tổ hợp khác kỳ:

- Đặt hàng tháng 11, thanh toán tháng 12.
- Thanh toán tháng 11, giao hàng tháng 12.
- Thanh toán tháng 11, hủy tháng 12, hoàn tiền tháng 1.
- Giao thành công tháng 11, trả hàng tháng 12.
- Giao thành công tháng 11, quyết toán ví tháng 12.
- Quyết toán tháng 11, shop rút tiền tháng 12.
- GHN thu COD tháng 11, chuyển tiền tháng 12.
- Phí GHN phát sinh tháng 11, thanh toán tháng 12.
- Affiliate đủ điều kiện tháng 11, chi trả tháng 12.
- Hoàn tiền được duyệt tháng 11 nhưng thực chi tháng 12.
- Đơn có nhiều sản phẩm được hoàn ở nhiều tháng khác nhau.
- GHN điều chỉnh phí của kỳ trước sau khi kỳ tài chính đã chốt.
- Hoàn tiền sau khi đã chốt báo cáo năm.

Không xóa dữ liệu kỳ trước chỉ vì trạng thái đơn hàng thay đổi ở kỳ sau.

Lưu đầy đủ thời điểm phát sinh, thời điểm ghi nhận, thời điểm thực thu hoặc thực chi và kỳ kế toán liên quan.

Các khoản tồn đọng phải được chuyển tiếp sang kỳ sau.

Công thức đối soát chung:

Số dư cuối kỳ = Số dư đầu kỳ + Phát sinh trong kỳ − Đã xử lý trong kỳ ± Điều chỉnh.

---

## 17. Kiểm tra các tình huống lỗi hệ thống

Bắt buộc kiểm tra:

- Webhook gửi trùng.
- Webhook đến sai thứ tự.
- Webhook đến chậm.
- Webhook bị mất.
- Background job chạy lại.
- Server bị dừng giữa quá trình xử lý.
- Database transaction thất bại.
- Giao dịch bên ngoài thành công nhưng lưu Database thất bại.
- Database ghi nhận thành công nhưng giao dịch bên ngoài thất bại.
- Admin thao tác nhiều lần.
- Hai admin xử lý cùng một yêu cầu.
- Hoàn tiền và quyết toán chạy đồng thời.
- Rút tiền và thu hồi công nợ chạy đồng thời.
- Thanh toán thành công đúng lúc đơn bị tự động hủy.
- GHN cập nhật giao thành công sau khi đơn đã được đánh dấu hủy.
- Thay đổi chính sách phí trong khi đơn đang vận chuyển.
- Thay đổi cấu hình voucher sau khi khách đặt hàng.
- Sai lệch múi giờ tại thời điểm chuyển tháng.

Sử dụng idempotency key, unique constraint, transaction, cơ chế kiểm soát đồng thời, retry an toàn và đối soát với hệ thống bên ngoài.

Không thực hiện lại một giao dịch chuyển tiền khi chưa xác định được kết quả của lần thực hiện trước.

Không tin tưởng tuyệt đối trạng thái từ Frontend hoặc webhook chưa được xác thực.

---

## 18. Kiểm tra và đối soát số liệu bắt buộc

Đảm bảo các điều kiện sau:

- Tổng thanh toán khách hàng bằng tổng online và COD trong cùng phạm vi.
- Tổng tiền hoàn thành công không vượt quá số tiền được phép hoàn.
- Tổng tiền phân bổ các đơn con khớp giao dịch thanh toán gốc.
- Không có đơn chưa đủ điều kiện nhưng đã được quyết toán.
- Không có khoản quyết toán bị cộng ví hai lần.
- Không có yêu cầu rút tiền bị chi trả hai lần.
- Không có khoản phí sàn bị ghi nhận hai lần.
- Không có khoản phí vận chuyển bị cộng lại khi thanh toán.
- Không có khoản COD bị cộng lại khi GHN chuyển tiền.
- Không có khoản hoàn tiền thất bại được ghi nhận là thực chi thành công.
- Không có voucher shop bị tính vào chi phí sàn.
- Không có voucher sàn bị bù trừ sai vào phí sàn.
- Không có tiền shop được hưởng bị tính thành chi phí hoạt động của sàn.
- Không có tiền thu hộ bị mặc định thành doanh thu tính thuế của sàn.
- Tổng số liệu trang tổng quan phải khớp với danh sách giao dịch chi tiết.

Nếu có sai lệch phải xác định được nguyên nhân và giao dịch liên quan.

Không sửa số liệu bằng cách hardcode, làm tròn tùy ý hoặc bỏ qua giao dịch lỗi.

---

## 19. Yêu cầu triển khai

Thực hiện theo trình tự:

**Task 1:** Rà soát toàn bộ source code, Database, API, service, background job và webhook liên quan.

**Task 2:** Vẽ lại luồng trạng thái đơn hàng, thanh toán, vận chuyển, hoàn tiền và quyết toán.

**Task 3:** Lập ma trận đầy đủ các trường hợp nghiệp vụ, bao gồm những trường hợp chưa được liệt kê nhưng phát hiện trong source code.

**Task 4:** Xác định những trường hợp hệ thống đang xử lý sai hoặc chưa hỗ trợ.

**Task 5:** Sửa nghiệp vụ ghi nhận giao dịch tài chính và các điều kiện cộng, trừ tiền.

**Task 6:** Sửa nghiệp vụ hủy đơn, trả hàng, hoàn tiền và công nợ.

**Task 7:** Sửa nghiệp vụ đối soát GHN, quyết toán 7 ngày, ví shop và rút tiền.

**Task 8:** Sửa API thống kê tài chính theo kỳ.

**Task 9:** Kiểm tra và sửa dữ liệu hiển thị trên Admin, Seller và các trang liên quan.

**Task 10:** Viết test tự động cho toàn bộ ma trận nghiệp vụ.

**Task 11:** Kiểm tra migration, dữ liệu lịch sử, build và kết quả test.

Ưu tiên sử dụng cấu trúc Database và service hiện tại nếu phù hợp.

Không tự ý xóa bảng, xóa dữ liệu, thay đổi số dư ví thực tế hoặc chạy giao dịch hoàn tiền, chuyển khoản thật trong quá trình kiểm thử.

Không tự ý thay đổi chính sách tài chính chưa được xác nhận.

Nếu phát hiện nghiệp vụ chưa có quy định rõ ràng, phải ghi lại vấn đề và yêu cầu xác nhận trước khi áp dụng.

---

## 20. Yêu cầu báo cáo kết quả

Sau khi hoàn thành, cung cấp báo cáo gồm:

- Danh sách toàn bộ trường hợp nghiệp vụ đã kiểm tra.
- Các trường hợp hệ thống đang xử lý đúng.
- Các trường hợp hệ thống đang xử lý sai.
- Các trường hợp chưa được hỗ trợ.
- Nguyên nhân gây sai lệch tài chính.
- Các thay đổi Database, Backend và API.
- Công thức tính cuối cùng của từng chỉ số.
- Ma trận ảnh hưởng tài chính của từng sự kiện.
- Kết quả kiểm thử từng trường hợp.
- Kết quả đối soát số liệu giữa các kỳ.
- Những dữ liệu lịch sử cần xử lý hoặc xác minh.
- Những chính sách còn cần xác nhận.
- Những vấn đề liên quan đến kế toán và thuế cần người phụ trách chuyên môn xác nhận.

Mỗi trường hợp kiểm thử phải có dữ liệu đầu vào, các bước thực hiện, số tiền kỳ vọng, số tiền thực tế, kỳ ghi nhận và kết quả đạt hoặc không đạt.

Không được kết luận hệ thống đã đúng nghiệp vụ nếu chưa kiểm tra cả các luồng thành công, luồng thất bại, luồng ngoại lệ và luồng phát sinh qua nhiều kỳ.

Mục tiêu cuối cùng là bất kỳ khoản tiền nào phát sinh trong hệ thống cũng phải xác định được nguồn gốc, bên sở hữu, bên đang giữ tiền, nghĩa vụ thanh toán, thời điểm ghi nhận và lịch sử xử lý đầy đủ.
