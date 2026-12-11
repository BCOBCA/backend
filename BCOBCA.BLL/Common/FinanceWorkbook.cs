using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using BCOBCA.BLL.DTOs;

namespace BCOBCA.BLL.Common;

public static class FinanceWorkbook
{
    public sealed record Sheet(string Name,string[] Headers,IEnumerable<object[]> Rows);
    public static byte[] WriteSheets(IReadOnlyList<Sheet> sheets)
    {
        if(sheets.Count is <1 or >20)throw new ArgumentOutOfRangeException(nameof(sheets));
        static string Escape(string text)=>System.Security.SecurityElement.Escape(text)!;
        using var output=new MemoryStream();
        using(var zip=new ZipArchive(output,ZipArchiveMode.Create,true)){
            void Part(string path,string value){using var writer=new StreamWriter(zip.CreateEntry(path).Open(),new UTF8Encoding(false));writer.Write(value);}
            var content=new StringBuilder("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
            var workbook=new StringBuilder("<workbook xmlns=\""+Spreadsheet+"\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>");
            var relationships=new StringBuilder("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"styles\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
            for(var i=0;i<sheets.Count;i++){
                var sheet=sheets[i];var index=i+1;
                if(sheet.Name.Length is <1 or >31||sheet.Name.IndexOfAny(['[',']',':','*','?','/','\\'])>=0)throw new ArgumentException("Tên sheet không hợp lệ.");
                using var source=new ZipArchive(new MemoryStream(WriteTable(sheet.Headers,sheet.Rows)),ZipArchiveMode.Read);
                void Copy(string original,string target){using var input=source.GetEntry(original)!.Open();using var destination=zip.CreateEntry(target).Open();input.CopyTo(destination);}
                Copy("xl/worksheets/sheet1.xml",$"xl/worksheets/sheet{index}.xml");if(i==0)Copy("xl/styles.xml","xl/styles.xml");
                content.Append($"<Override PartName=\"/xl/worksheets/sheet{index}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
                workbook.Append($"<sheet name=\"{Escape(sheet.Name)}\" sheetId=\"{index}\" r:id=\"rId{index}\"/>");
                relationships.Append($"<Relationship Id=\"rId{index}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{index}.xml\"/>");
            }
            Part("[Content_Types].xml",content.Append("</Types>").ToString());Part("xl/workbook.xml",workbook.Append("</sheets></workbook>").ToString());Part("xl/_rels/workbook.xml.rels",relationships.Append("</Relationships>").ToString());
            Part("_rels/.rels","<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
        }
        return output.ToArray();
    }
    private const string Spreadsheet="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    public static byte[] Write(IEnumerable<FinanceRecordDto> records)=>WriteTable(["Thời gian (Việt Nam)","Mã giao dịch","Loại","Nhóm","Đối tượng","Số tiền (VND)","Phí / điều chỉnh","Số tiền liên quan","Trạng thái","Tham chiếu","Nội dung","Phương thức","Khách hàng","Đã hoàn cho đơn"],records.Select(r=>new object[]{r.CreatedAt.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-dd HH:mm:ss"),r.Code,r.Type,r.Category,r.StoreName,r.Amount,r.FeeAmount,r.SecondaryAmount,r.Status,r.Reference,r.Reason,r.PaymentMethod,r.CustomerName,r.RefundedAmount}));

    public static byte[] WriteTable(string[] headers,IEnumerable<object[]> records)
    {
        using var output=new MemoryStream();
        using(var zip=new ZipArchive(output,ZipArchiveMode.Create,true))
        {
            void Part(string path,string value){using var writer=new StreamWriter(zip.CreateEntry(path).Open(),new UTF8Encoding(false));writer.Write(value);}
            Part("[Content_Types].xml","<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>");
            Part("_rels/.rels","<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Part("xl/workbook.xml","<workbook xmlns=\""+Spreadsheet+"\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"Tai chinh\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Part("xl/_rels/workbook.xml.rels","<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>");
            Part("xl/styles.xml","<styleSheet xmlns=\""+Spreadsheet+"\"><numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"#,##0.##\"/></numFmts><fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts><fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills><borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs><cellXfs count=\"3\"><xf xfId=\"0\"/><xf xfId=\"0\" numFmtId=\"164\" applyNumberFormat=\"1\"/><xf xfId=\"0\" fontId=\"1\" applyFont=\"1\"/></cellXfs></styleSheet>");
            using var sheet=XmlWriter.Create(zip.CreateEntry("xl/worksheets/sheet1.xml").Open(),new XmlWriterSettings{Encoding=new UTF8Encoding(false),CloseOutput=true,CheckCharacters=false});
            sheet.WriteStartElement("worksheet",Spreadsheet);sheet.WriteStartElement("sheetViews",Spreadsheet);sheet.WriteStartElement("sheetView",Spreadsheet);sheet.WriteAttributeString("workbookViewId","0");sheet.WriteStartElement("pane",Spreadsheet);sheet.WriteAttributeString("ySplit","1");sheet.WriteAttributeString("topLeftCell","A2");sheet.WriteAttributeString("state","frozen");sheet.WriteEndElement();sheet.WriteEndElement();sheet.WriteEndElement();
            sheet.WriteStartElement("cols",Spreadsheet);sheet.WriteStartElement("col",Spreadsheet);sheet.WriteAttributeString("min","1");sheet.WriteAttributeString("max",headers.Length.ToString(CultureInfo.InvariantCulture));sheet.WriteAttributeString("width","23");sheet.WriteAttributeString("customWidth","1");sheet.WriteEndElement();sheet.WriteEndElement();
            sheet.WriteStartElement("sheetData",Spreadsheet);int row=0;
            void Cells(object[] cells,bool heading=false){row++;sheet.WriteStartElement("row",Spreadsheet);sheet.WriteAttributeString("r",row.ToString(CultureInfo.InvariantCulture));for(int i=0;i<cells.Length;i++){
                sheet.WriteStartElement("c",Spreadsheet);sheet.WriteAttributeString("r",$"{(char)('A'+i)}{row}");
                if(cells[i] is decimal money){sheet.WriteAttributeString("s","1");sheet.WriteElementString("v",Spreadsheet,money.ToString(CultureInfo.InvariantCulture));}
                else{sheet.WriteAttributeString("t","inlineStr");if(heading)sheet.WriteAttributeString("s","2");sheet.WriteStartElement("is",Spreadsheet);sheet.WriteStartElement("t",Spreadsheet);sheet.WriteAttributeString("xml","space","http://www.w3.org/XML/1998/namespace","preserve");
                    // inlineStr never executes a formula, even when user text starts with '='.
                    sheet.WriteString(new string((cells[i]?.ToString()??"").Where(XmlConvert.IsXmlChar).ToArray()));sheet.WriteEndElement();sheet.WriteEndElement();}
                sheet.WriteEndElement();}sheet.WriteEndElement();}
            Cells(headers.Cast<object>().ToArray(),true);
            foreach(var rowValues in records)Cells(rowValues);
            sheet.WriteEndElement();sheet.WriteStartElement("autoFilter",Spreadsheet);sheet.WriteAttributeString("ref",$"A1:{(char)('A'+headers.Length-1)}{row}");sheet.WriteEndElement();sheet.WriteEndElement();
        }
        return output.ToArray();
    }
}
