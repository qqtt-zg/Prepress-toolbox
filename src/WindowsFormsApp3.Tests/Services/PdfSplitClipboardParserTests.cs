using System.Collections.Generic;
using WindowsFormsApp3.Helpers;
using WindowsFormsApp3.Services;
using Xunit;

namespace WindowsFormsApp3.Tests.Services
{
    public class PdfSplitClipboardParserTests
    {
        [Fact]
        public void Parse_StandardExcelTwoColumns_ReturnsCorrectList()
        {
            string clipboard = "文件名\t页数\r\n画册封面\t4\r\n画册内页\t16\r\n画册封底\t4";
            var result = PdfSplitClipboardParser.Parse(clipboard);

            Assert.Equal(3, result.Count);
            Assert.Equal("画册封面.pdf", result[0].FileName);
            Assert.Equal(4, result[0].PageCount);
            Assert.Equal("画册内页.pdf", result[1].FileName);
            Assert.Equal(16, result[1].PageCount);
            Assert.Equal("画册封底.pdf", result[2].FileName);
            Assert.Equal(4, result[2].PageCount);
        }

        [Fact]
        public void Parse_SingleColumnNumbers_AutoGeneratesFileNames()
        {
            string clipboard = "2\r\n4\r\n8";
            var result = PdfSplitClipboardParser.Parse(clipboard, "说明书.pdf");

            Assert.Equal(3, result.Count);
            Assert.Equal("说明书_01.pdf", result[0].FileName);
            Assert.Equal(2, result[0].PageCount);
            Assert.Equal("说明书_02.pdf", result[1].FileName);
            Assert.Equal(4, result[1].PageCount);
            Assert.Equal("说明书_03.pdf", result[2].FileName);
            Assert.Equal(8, result[2].PageCount);
        }

        [Fact]
        public void Parse_ReversedColumns_DetectsPagesCorrectly()
        {
            // 列0是页数，列1是文件名
            string clipboard = "4\t第一部分\r\n10\t第二部分";
            var result = PdfSplitClipboardParser.Parse(clipboard);

            Assert.Equal(2, result.Count);
            Assert.Equal("第一部分.pdf", result[0].FileName);
            Assert.Equal(4, result[0].PageCount);
            Assert.Equal("第二部分.pdf", result[1].FileName);
            Assert.Equal(10, result[1].PageCount);
        }

        [Fact]
        public void Parse_CsvFormat_ParsesCorrectly()
        {
            string clipboard = "\"文件A, 带逗号\",6\r\n文件B,12";
            var result = PdfSplitClipboardParser.Parse(clipboard);

            Assert.Equal(2, result.Count);
            Assert.Equal("文件A, 带逗号.pdf", result[0].FileName);
            Assert.Equal(6, result[0].PageCount);
            Assert.Equal("文件B.pdf", result[1].FileName);
            Assert.Equal(12, result[1].PageCount);
        }

        [Fact]
        public void Parse_EmptyOrNullText_ReturnsEmptyList()
        {
            Assert.Empty(PdfSplitClipboardParser.Parse(null));
            Assert.Empty(PdfSplitClipboardParser.Parse("   "));
            Assert.Empty(PdfSplitClipboardParser.Parse("\r\n\r\n"));
        }
    }
}
