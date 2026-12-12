using Xunit;
using Tedd.TUI;
using System;

namespace Tedd.TUI.Tests
{
    public class VirtualBufferTests
    {
        [Fact]
        public void FillRect_ClippedRowsPreserveNeighborsAndPackedColors()
        {
            var foreground = TuiColor.FromArgb(0x80345678);
            var background = TuiColor.FromArgb(0x20123456);
            var painted = new Cell('Ω', foreground, background);
            var empty = new Cell(' ', TuiColor.Transparent, TuiColor.Transparent);

            for (int width = 0; width <= 33; width++)
            {
                var buffer = new VirtualBuffer(width + 4, 4);
                buffer.Clear(TuiColor.Transparent);
                buffer.PushClip(new Rect(1, 1, width, 2));
                buffer.FillRect(-1, 0, width + 6, 4, painted.Character, foreground, background);

                for (int y = 0; y < buffer.Height; y++)
                for (int x = 0; x < buffer.Width; x++)
                {
                    bool inside = y is 1 or 2 && x >= 1 && x <= width;
                    Assert.Equal(inside ? painted : empty, buffer.GetPixel(x, y));
                }
            }
        }

        [Theory]
        [InlineData(0, 0, 'A', true)] // Valid
        [InlineData(-1, 0, 'B', false)] // Invalid X
        [InlineData(0, -1, 'B', false)] // Invalid Y
        [InlineData(10, 0, 'B', false)] // Max X (Width=10, 0..9)
        [InlineData(0, 10, 'B', false)] // Max Y (Height=10, 0..9)
        public void TestSetPixel_Bounds(int x, int y, char c, bool shouldSet)
        {
            var buffer = new VirtualBuffer(10, 10);

            // Set pixel
            buffer.SetPixel(x, y, c, ConsoleColor.White, ConsoleColor.Black);

            // If it should set, verify it did.
            if (shouldSet)
            {
                Assert.Equal(c, buffer.GetPixel(x, y).Character);
            }
            else
            {
                // If invalid, checking if it was set is tricky because GetPixel also returns default for OOB.
                // We mainly check that it didn't throw and maybe check a valid neighbor didn't change?
                // But the previous test logic was checking edges.

                // Let's just rely on no exception being thrown as the primary check for bounds safety,
                // and if x,y are within bounds (but rejected by logic? No, bounds logic is the only thing).

                // Actually, if it's OOB, GetPixel returns default ' '.
                // So we can assert GetPixel(x,y) returns ' ' if OOB?
                // Wait, GetPixel also has bounds check.

                var pixel = buffer.GetPixel(x, y);
                // If we set 'B' but it was invalid, we expect default ' '.
                Assert.NotEqual(c, pixel.Character);
                Assert.Equal(' ', pixel.Character);
            }
        }

        [Fact]
        public void TestClipping()
        {
            var buffer = new VirtualBuffer(20, 20);

            // Push clip 5,5 size 10x10. (Region 5,5 to 15,15)
            buffer.PushClip(new Rect(5, 5, 10, 10));

            // Inside clip
            buffer.SetPixel(5, 5, 'I', ConsoleColor.White, ConsoleColor.Black);
            Assert.Equal('I', buffer.GetPixel(5, 5).Character);

            // Outside clip
            buffer.SetPixel(4, 5, 'O', ConsoleColor.White, ConsoleColor.Black);
            Assert.Equal(' ', buffer.GetPixel(4, 5).Character); // Should be empty

            buffer.SetPixel(15, 15, 'O', ConsoleColor.White, ConsoleColor.Black); // 15 is limit (start 5 + width 10 = 15). So index 15 is outside. Indices are 5..14.
            Assert.Equal(' ', buffer.GetPixel(15, 15).Character);

            buffer.SetPixel(14, 14, 'I', ConsoleColor.White, ConsoleColor.Black);
            Assert.Equal('I', buffer.GetPixel(14, 14).Character);

            // Nested Clip
            // Current Clip: 5,5 10x10.
            // New Clip: 6,6 2x2. (Region 6,6 to 8,8)
            buffer.PushClip(new Rect(6, 6, 2, 2));

            buffer.SetPixel(5, 5, 'X', ConsoleColor.White, ConsoleColor.Black); // Was valid, now invalid
            Assert.Equal('I', buffer.GetPixel(5, 5).Character); // Should remain 'I' from before, not 'X'

            buffer.SetPixel(6, 6, 'N', ConsoleColor.White, ConsoleColor.Black);
            Assert.Equal('N', buffer.GetPixel(6, 6).Character);

            buffer.PopClip();

            // Should be back to 5,5 10x10
            buffer.SetPixel(5, 5, 'Y', ConsoleColor.White, ConsoleColor.Black);
            Assert.Equal('Y', buffer.GetPixel(5, 5).Character);

            buffer.PopClip();
            // No clip (full buffer)
            buffer.SetPixel(0, 0, 'Z', ConsoleColor.White, ConsoleColor.Black);
            Assert.Equal('Z', buffer.GetPixel(0, 0).Character);
        }

        [Fact]
        public void TestClear()
        {
            var buffer = new VirtualBuffer(10, 10);
            buffer.SetPixel(5, 5, 'A', ConsoleColor.Red, ConsoleColor.Blue);

            // Verify set
            var cell = buffer.GetPixel(5, 5);
            Assert.Equal('A', cell.Character);
            Assert.Equal(ConsoleColor.Red, cell.Foreground);
            Assert.Equal(ConsoleColor.Blue, cell.Background);

            buffer.Clear();

            // Verify cleared
            cell = buffer.GetPixel(5, 5);
            Assert.Equal(' ', cell.Character);
            Assert.Equal(ConsoleColor.White, cell.Foreground);
            Assert.Equal(ConsoleColor.Black, cell.Background);

            // Verify clip stack is cleared?
            // Push clip, clear, try set outside clip.
            buffer.PushClip(new Rect(0, 0, 1, 1));
            buffer.Clear(); // Should reset clip stack

            buffer.SetPixel(5, 5, 'B', ConsoleColor.White, ConsoleColor.Black);
            Assert.Equal('B', buffer.GetPixel(5, 5).Character);
        }

        [Fact]
        public void TestGetPixel_Bounds()
        {
            var buffer = new VirtualBuffer(10, 10);

            // Out of bounds get should return default empty cell
            var cell = buffer.GetPixel(-1, 0);
            Assert.Equal(' ', cell.Character);

            cell = buffer.GetPixel(100, 0);
            Assert.Equal(' ', cell.Character);
        }

        [Theory]
        [InlineData(-100, -100)]
        [InlineData(int.MinValue, int.MinValue)]
        [InlineData(int.MaxValue, int.MaxValue)]
        [InlineData(1000, 1000)]
        public void TestSetPixel_OutOfBounds_DoesNotThrow(int x, int y)
        {
            var buffer = new VirtualBuffer(10, 10);

            // Should not throw
            var exception = Record.Exception(() =>
                buffer.SetPixel(x, y, 'X', ConsoleColor.White, ConsoleColor.Black));

            Assert.Null(exception);
        }

        [Fact]
        public void TestPushClip_EmptyRect()
        {
            var buffer = new VirtualBuffer(10, 10);

            // Push empty clip
            buffer.PushClip(new Rect(0, 0, 0, 0));

            // Try to set pixel (should be clipped)
            buffer.SetPixel(0, 0, 'X', ConsoleColor.White, ConsoleColor.Black);

            Assert.Equal(' ', buffer.GetPixel(0, 0).Character);

            buffer.PopClip();

            // Should work now
            buffer.SetPixel(0, 0, 'X', ConsoleColor.White, ConsoleColor.Black);
            Assert.Equal('X', buffer.GetPixel(0, 0).Character);
        }

        [Fact]
        public void TestPushClip_Intersect_ResultEmpty()
        {
            var buffer = new VirtualBuffer(20, 20);

            buffer.PushClip(new Rect(0, 0, 5, 5));
            // Push non-intersecting clip (start at 10,10)
            buffer.PushClip(new Rect(10, 10, 5, 5));

            // Result intersection should be empty or invalid (width <= 0)
            // VirtualBuffer intersection logic uses Max/Min.
            // X = Max(0, 10) = 10.
            // R = Min(5, 15) = 5.
            // Width = Max(0, 5 - 10) = 0.

            var clip = buffer.GetClip();
            Assert.Equal(0, clip.Width);
            Assert.Equal(0, clip.Height);

            // Try set pixel in the second rect area
            buffer.SetPixel(10, 10, 'X', ConsoleColor.White, ConsoleColor.Black);
            Assert.Equal(' ', buffer.GetPixel(10, 10).Character);
        }

        [Fact]
        public void FillRect_WithClipBeyondBuffer_DoesNotThrow()
        {
            var buffer = new VirtualBuffer(10, 10);
            // Clip extends past the buffer (as ScrollViewer can push with absolute layout coords).
            buffer.PushClip(new Rect(0, 0, 20, 20));

            var ex = Record.Exception(() =>
                buffer.FillRect(-5, -5, 30, 30, '#', TuiColor.White, TuiColor.Black));

            Assert.Null(ex);
            Assert.Equal('#', buffer.GetPixel(0, 0).Character);
            Assert.Equal('#', buffer.GetPixel(9, 9).Character);
        }

        [Fact]
        public void DrawHLine_WithClipBeyondBuffer_DoesNotThrow()
        {
            var buffer = new VirtualBuffer(10, 10);
            buffer.PushClip(new Rect(0, 0, 20, 20));

            var ex = Record.Exception(() =>
                buffer.DrawHLine(-2, 5, 20, '-', TuiColor.White, TuiColor.Black));

            Assert.Null(ex);
            Assert.Equal('-', buffer.GetPixel(0, 5).Character);
            Assert.Equal('-', buffer.GetPixel(9, 5).Character);
        }

        [Fact]
        public void TestClear_ResetsClipStack()
        {
            var buffer = new VirtualBuffer(10, 10);
            buffer.PushClip(new Rect(0, 0, 2, 2));

            buffer.Clear();

            // Clip should be reset to full buffer
            var clip = buffer.GetClip();
            Assert.Equal(0, clip.X);
            Assert.Equal(0, clip.Y);
            Assert.Equal(10, clip.Width);
            Assert.Equal(10, clip.Height);

            // Pixel outside previous clip should now work
            buffer.SetPixel(5, 5, 'X', ConsoleColor.White, ConsoleColor.Black);
            Assert.Equal('X', buffer.GetPixel(5, 5).Character);
        }
    }
}
