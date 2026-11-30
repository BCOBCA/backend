using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace BCOBCA.BLL.Common;

public static class CarrierCodRules
{
    public static void Bank(string bin,string name,string number,string holder)
    {
        if (!Regex.IsMatch(bin ?? "",@"^[0-9]{6}$") || !Regex.IsMatch(number ?? "",@"^[0-9]{1,19}$")
            || string.IsNullOrWhiteSpace(name) || name.Length > 100 || string.IsNullOrWhiteSpace(holder) || holder.Length > 100)
            throw new BusinessException("Nhập BIN ngân hàng 6 số, số tài khoản tối đa 19 số và tên chủ tài khoản.");
    }
    public static string Payload(string bin,string account,decimal amount,string content)
    {
        Bank(bin,"Bank",account,"Holder");MarketplaceMoneyRules.Money(amount);
        if (amount <= 0 || decimal.Truncate(amount) != amount || !Regex.IsMatch(content,@"^[A-Z0-9]{1,25}$"))
            throw new BusinessException("QR COD cần số nguyên đồng và nội dung chuyển khoản hợp lệ.");
        static string Field(string id,string value) => id+value.Length.ToString("D2",CultureInfo.InvariantCulture)+value;
        var beneficiary=Field("00",bin)+Field("01",account);
        var merchant=Field("00","A000000727")+Field("01",beneficiary)+Field("02","QRIBFTTA");
        var payload=Field("00","01")+Field("01","12")+Field("38",merchant)+Field("53","704")
            +Field("54",amount.ToString("0",CultureInfo.InvariantCulture))+Field("58","VN")+Field("62",Field("08",content))+"6304";
        var crc=0xffff;
        foreach(var value in Encoding.UTF8.GetBytes(payload))
        {
            crc ^= value << 8;
            for(var bit=0;bit<8;bit++)crc=(crc & 0x8000)!=0 ? ((crc<<1)^0x1021)&0xffff : (crc<<1)&0xffff;
        }
        return payload+crc.ToString("X4",CultureInfo.InvariantCulture);
    }
    public static void Evidence(byte[] content,string contentType,string fileName)
    {
        if(content==null || content.Length is < 12 or > 5242880 || string.IsNullOrWhiteSpace(fileName) || fileName.Length>150 || fileName.Any(char.IsControl))
            throw new BusinessException("Ảnh chứng từ không hợp lệ hoặc vượt 5 MB.");
        var bytes=content.AsSpan();
        var valid=contentType switch {
            "image/png"=>bytes.StartsWith(new byte[]{137,80,78,71,13,10,26,10}),
            "image/jpeg"=>bytes[0]==255 && bytes[1]==216 && bytes[2]==255,
            "image/webp"=>bytes[..4].SequenceEqual("RIFF"u8) && bytes.Slice(8,4).SequenceEqual("WEBP"u8),
            _=>false };
        if(!valid)throw new BusinessException("Chỉ nhận ảnh chứng từ PNG, JPEG hoặc WebP đúng định dạng.");
    }
}
