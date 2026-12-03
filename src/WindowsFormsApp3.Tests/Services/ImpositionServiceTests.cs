using System.Threading.Tasks;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Services;
using WindowsFormsApp3.Utils;
using Xunit;

namespace WindowsFormsApp3.Tests.Services
{
    public class ImpositionServiceTests
    {
        [Theory]
        [InlineData(30.999992f, true, PdfPageBoxSource.Automatic, 3, 10, 270)]
        [InlineData(31.000002f, true, PdfPageBoxSource.Automatic, 3, 10, 270)]
        [InlineData(31.000002f, false, PdfPageBoxSource.Automatic, 5, 4, 0)]
        [InlineData(31.000002f, true, PdfPageBoxSource.CropBox, 5, 4, 0)]
        [InlineData(31.000002f, true, PdfPageBoxSource.MediaBox, 5, 4, 0)]
        public async Task CalculateRollMaterialLayoutAsync_ShouldUseAlignedOutputSizeWhenEnabled(
            float shortSide, bool addPdfLayers, PdfPageBoxSource source, int rows, int columns, int rotation)
        {
            var config = new RollMaterialConfiguration
            {
                FixedWidth = 320,
                MinLength = 150,
                MarginLeft = 8,
                MarginRight = 2,
                MarginTop = 0,
                MarginBottom = 0,
                RotationMode = RollRotationMode.Auto
            };
            var pdfInfo = CreatePdfInfo(72.999954f, shortSide);
            var layoutInfo = ImpositionService.GetPdfInfoForOutputLayout(pdfInfo, addPdfLayers, source);

            ImpositionResult result = await new ImpositionService().CalculateRollMaterialLayoutAsync(config, layoutInfo);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(rows, result.Rows);
            Assert.Equal(columns, result.Columns);
            Assert.Equal(rotation, result.RotationAngle);
            Assert.Equal(shortSide, pdfInfo.CropBoxHeight);
        }

        [Fact]
        public void GetPdfInfoForOutputLayout_ShouldAlignMediaBoxAndKeepPageRotation()
        {
            var pdfInfo = new ImpositionPdfInfo
            {
                FirstPageSize = new PageSize(73.049, 31.000002),
                PageRotation = 90
            };

            var layoutInfo = ImpositionService.GetPdfInfoForOutputLayout(pdfInfo, true, PdfPageBoxSource.Automatic);

            Assert.False(layoutInfo.HasCropBox);
            Assert.Equal(31f, layoutInfo.GetEffectivePageWidth());
            Assert.Equal(73.1f, layoutInfo.GetEffectivePageHeight());
            Assert.Equal(73.049, pdfInfo.FirstPageSize.Width);
        }

        [Fact]
        public async Task CalculateFlatSheetLayoutAsync_ShouldFail_WhenRequestedLayoutDoesNotFit()
        {
            var config = new FlatSheetConfiguration
            {
                PaperWidth = 220,
                PaperHeight = 120,
                MarginTop = 10,
                MarginBottom = 10,
                MarginLeft = 10,
                MarginRight = 10,
                Rows = 2,
                Columns = 2
            };

            ImpositionResult result = await new ImpositionService().CalculateFlatSheetLayoutAsync(config, CreatePdfInfo(100, 100));

            Assert.False(result.Success);
            Assert.Contains("无法容纳", result.ErrorMessage);
        }

        [Fact]
        public async Task CalculateRollMaterialLayoutAsync_ShouldUseMaximumOfRequestedRowsAndMinimumLengthRows()
        {
            var config = new RollMaterialConfiguration
            {
                FixedWidth = 220,
                MinLength = 350,
                MarginTop = 10,
                MarginBottom = 10,
                MarginLeft = 10,
                MarginRight = 10,
                Rows = 2,
                Columns = 2
            };

            ImpositionResult result = await new ImpositionService().CalculateRollMaterialLayoutAsync(
                config, CreatePdfInfo(100, 100), rotationMode: RollRotationMode.Force0Degree);

            Assert.True(result.Success);
            Assert.Equal(4, result.Rows);
            Assert.Equal(2, result.Columns);
            Assert.Equal(420f, result.ActualMaterialLength.GetValueOrDefault());
        }

        [Fact]
        public async Task CalculateRollMaterialLayoutAsync_ShouldFail_WhenRequestedColumnsExceedFixedWidth()
        {
            var config = new RollMaterialConfiguration
            {
                FixedWidth = 220,
                MinLength = 100,
                MarginLeft = 10,
                MarginRight = 10,
                Columns = 3
            };

            ImpositionResult result = await new ImpositionService().CalculateRollMaterialLayoutAsync(
                config, CreatePdfInfo(100, 100), rotationMode: RollRotationMode.Force0Degree);

            Assert.False(result.Success);
            Assert.Contains("固定宽度", result.ErrorMessage);
        }

        [Fact]
        public async Task CalculateRollMaterialLayoutAsync_SquareSizeWithFloatVariance_ShouldDefaultToNoRotation()
        {
            var config = new RollMaterialConfiguration
            {
                FixedWidth = 320,
                MinLength = 100,
                MarginTop = 2,
                MarginBottom = 2,
                MarginLeft = 2,
                MarginRight = 2
            };

            // 模拟 54.00345 x 54.00310 mm 的 CorelDRAW 铭牌正方形尺寸（差值 0.00035mm <= 0.09mm）
            var pdfInfo = CreatePdfInfo(54.00345f, 54.00310f);
            ImpositionResult result = await new ImpositionService().CalculateRollMaterialLayoutAsync(config, pdfInfo);

            Assert.True(result.Success);
            Assert.False(result.UseRotation);
            Assert.Equal(0, result.RotationAngle);
        }

        [Fact]
        public async Task CalculateRollMaterialLayoutAsync_SquareSize_ShouldRespectManualForce270Rotation()
        {
            var config = new RollMaterialConfiguration
            {
                FixedWidth = 320,
                MinLength = 100,
                MarginTop = 2,
                MarginBottom = 2,
                MarginLeft = 2,
                MarginRight = 2
            };

            var pdfInfo = CreatePdfInfo(54.00345f, 54.00310f);
            ImpositionResult result = await new ImpositionService().CalculateRollMaterialLayoutAsync(
                config, pdfInfo, rotationMode: RollRotationMode.Force270Degree);

            Assert.True(result.Success);
            Assert.True(result.UseRotation);
            Assert.Equal(270, result.RotationAngle);
        }

        private static ImpositionPdfInfo CreatePdfInfo(float width, float height)
        {
            return new ImpositionPdfInfo
            {
                CropBoxWidth = width,
                CropBoxHeight = height,
                HasCropBox = true
            };
        }
    }
}
