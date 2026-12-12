using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Services;
using Xunit;

namespace WindowsFormsApp3.Tests.Services
{
    public class BatchFileItemSortServiceTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Sort_ShouldKeepUnmatchedRowsBeforeMatchedRows_InBothDirections(bool ascending)
        {
            var items = new List<BatchFileItem>
            {
                new BatchFileItem { FileName = "A.pdf", Quantity = "10", IsExcelMatched = true },
                new BatchFileItem { FileName = "Z.pdf", Quantity = "30", IsExcelMatched = false },
                new BatchFileItem { FileName = "B.pdf", Quantity = "20", IsExcelMatched = true },
                new BatchFileItem { FileName = "Y.pdf", Quantity = "40", IsExcelMatched = false }
            };

            List<BatchFileItem> result = BatchFileItemSortService.Sort(items, nameof(BatchFileItem.Quantity), ascending);

            Assert.Equal(new[] { false, false, true, true }, result.Select(item => item.IsExcelMatched));
            Assert.Equal(
                ascending ? new[] { "Z.pdf", "Y.pdf" } : new[] { "Y.pdf", "Z.pdf" },
                result.Take(2).Select(item => item.FileName));
        }

        [Fact]
        public void Sort_ShouldSupportEveryVisibleColumn()
        {
            var items = new List<BatchFileItem>
            {
                new BatchFileItem { Index = 2, SerialNumber = "02", FileName = "B.pdf", OrderNumber = "B", Quantity = "20", PageCount = 2, Dimensions = "20×20", LayoutInfo = "2版" },
                new BatchFileItem { Index = 1, SerialNumber = "01", FileName = "A.pdf", OrderNumber = "A", Quantity = "10", PageCount = 1, Dimensions = "10×10", LayoutInfo = "1版" }
            };
            string[] properties =
            {
                nameof(BatchFileItem.SerialNumber), nameof(BatchFileItem.FileName), nameof(BatchFileItem.OrderNumber),
                nameof(BatchFileItem.Quantity), nameof(BatchFileItem.PageCount), nameof(BatchFileItem.Dimensions),
                nameof(BatchFileItem.LayoutInfo)
            };

            foreach (string property in properties)
            {
                List<BatchFileItem> result = BatchFileItemSortService.Sort(items, property, true);
                Assert.Equal("A.pdf", result[0].FileName);
            }
        }

        [Fact]
        public void Sort_FileName_ShouldMatchWindowsExplorerNaturalOrder()
        {
            var items = new[]
            {
                "690-10.pdf",
                "690-2.pdf",
                "690-100.pdf",
                "铭牌 10.pdf",
                "铭牌.pdf",
                "铭牌 2.pdf",
                "AB10.pdf",
                "ab2.pdf"
            }.Select(name => new BatchFileItem { FileName = name }).ToList();

            var asc = BatchFileItemSortService.Sort(items, nameof(BatchFileItem.FileName), true)
                .Select(item => item.FileName)
                .ToArray();
            Assert.Equal(new[]
            {
                "690-2.pdf",
                "690-10.pdf",
                "690-100.pdf",
                "ab2.pdf",
                "AB10.pdf",
                "铭牌.pdf",
                "铭牌 2.pdf",
                "铭牌 10.pdf"
            }, asc);

            var desc = BatchFileItemSortService.Sort(items, nameof(BatchFileItem.FileName), false)
                .Select(item => item.FileName)
                .ToArray();
            Assert.Equal(asc.Reverse().ToArray(), desc);
        }

        [Fact]
        public void Sort_SerialNumber_ShouldUseNaturalNumericOrder_AndKeepBlankAtEnd()
        {
            var items = new[]
            {
                new BatchFileItem { SerialNumber = "10", FileName = "10.pdf" },
                new BatchFileItem { SerialNumber = "2", FileName = "2.pdf" },
                new BatchFileItem { SerialNumber = " ", FileName = "blank.pdf" },
                new BatchFileItem { SerialNumber = "100", FileName = "100.pdf" },
                new BatchFileItem { SerialNumber = "1", FileName = "1.pdf" },
                new BatchFileItem { SerialNumber = " 3 ", FileName = "3.pdf" },
                new BatchFileItem { SerialNumber = "11", FileName = "11.pdf" },
                new BatchFileItem { SerialNumber = "A-10", FileName = "A10.pdf" },
                new BatchFileItem { SerialNumber = "A-2", FileName = "A2.pdf" },
                new BatchFileItem { SerialNumber = "A-008", FileName = "A008.pdf" }
            };

            var asc = BatchFileItemSortService.Sort(items, nameof(BatchFileItem.SerialNumber), true)
                .Select(item => item.SerialNumber)
                .ToArray();
            Assert.Equal(new[] { "1", "2", " 3 ", "10", "11", "100", "A-2", "A-008", "A-10", " " }, asc);

            var desc = BatchFileItemSortService.Sort(items, nameof(BatchFileItem.SerialNumber), false)
                .Select(item => item.SerialNumber)
                .ToArray();
            Assert.Equal(new[] { "A-10", "A-008", "A-2", "100", "11", "10", " 3 ", "2", "1", " " }, desc);
        }

        [Fact]
        public void Sort_SecondaryTieBreaker_ShouldUseExplorerFileNameOrder()
        {
            var items = new[]
            {
                new BatchFileItem { Quantity = "100", FileName = "图10.pdf" },
                new BatchFileItem { Quantity = "100", FileName = "图2.pdf" },
                new BatchFileItem { Quantity = "100", FileName = "图1.pdf" }
            };

            var result = BatchFileItemSortService.Sort(items, nameof(BatchFileItem.Quantity), true)
                .Select(item => item.FileName)
                .ToArray();
            Assert.Equal(new[] { "图1.pdf", "图2.pdf", "图10.pdf" }, result);
        }

        [Fact]
        public void RemoveByPaths_ShouldRemoveItemsFromBatchAndGroupsAndDropEmptyGroups()
        {
            var keep = new BatchFileItem { FilePath = @"C:\monitor\keep.pdf" };
            var remove = new BatchFileItem { FilePath = @"C:\monitor\remove.pdf" };
            var batchItems = new BindingList<BatchFileItem>(new List<BatchFileItem> { keep, remove });
            var groups = new List<BatchProcessGroup>
            {
                new BatchProcessGroup { GroupId = "keep", Items = new List<BatchFileItem> { keep } },
                new BatchProcessGroup { GroupId = "remove", Items = new List<BatchFileItem> { remove } }
            };

            BatchFileItemCollectionService.RemoveByPaths(batchItems, groups, new[] { remove.FilePath });

            Assert.Single(batchItems);
            Assert.Same(keep, batchItems[0]);
            Assert.Single(groups);
            Assert.Equal("keep", groups[0].GroupId);
        }

        [Fact]
        public void MoveByOffset_ShouldMoveSelectedContiguousRowsAsOneBlock()
        {
            var items = new BindingList<BatchFileItem>(new List<BatchFileItem>
            {
                new BatchFileItem { FilePath = @"C:\monitor\A.pdf" },
                new BatchFileItem { FilePath = @"C:\monitor\B.pdf" },
                new BatchFileItem { FilePath = @"C:\monitor\C.pdf" },
                new BatchFileItem { FilePath = @"C:\monitor\D.pdf" }
            });

            bool moved = BatchFileItemCollectionService.MoveByOffset(
                items,
                new[] { @"C:\monitor\B.pdf", @"C:\monitor\C.pdf" },
                -1);

            Assert.True(moved);
            Assert.Equal(new[] { "B.pdf", "C.pdf", "A.pdf", "D.pdf" }, items.Select(item => System.IO.Path.GetFileName(item.FilePath)));
        }
    }
}
