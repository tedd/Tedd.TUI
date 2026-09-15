using System.Text;
using Tedd.TUI.Platform.Console.Tests.TestInfrastructure;

namespace Tedd.TUI.Platform.LinuxTerminal.Tests;

[Collection(ConsoleOutCollection.Name)] // SetText writes straight to Console.Out
public class Osc52ClipboardTests
{
    private const string Osc52 = "\e]52;c;";
    private const string Bel = "\a";

    [Fact]
    public void Osc52Clipboard_WritesEscapeSequenceAndIsWriteOnly()
    {
        var clipboard = new Osc52Clipboard();
        using var capture = new ConsoleOutCapture();

        clipboard.SetText("Hello");

        var expectedPayload = Convert.ToBase64String(Encoding.UTF8.GetBytes("Hello"));
        Assert.Equal($"\x1b]52;c;{expectedPayload}\x07", capture.Text);
        Assert.Null(clipboard.GetText());
    }

    [Fact]
    public void LongText_IsTruncatedTo50000Characters()
    {
        var text = new string('a', 60_000);
        using var capture = new ConsoleOutCapture();

        new Osc52Clipboard().SetText(text);

        var expectedPayload = Convert.ToBase64String(Encoding.UTF8.GetBytes(text.Substring(0, 50_000)));
        Assert.Equal(Osc52 + expectedPayload + Bel, capture.Text);
    }

    [Fact]
    public void NullText_IsSentAsAnEmptyPayload()
    {
        using var capture = new ConsoleOutCapture();

        new Osc52Clipboard().SetText(null!);

        Assert.Equal(Osc52 + Bel, capture.Text);
    }
}
