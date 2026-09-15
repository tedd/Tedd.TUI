using System.ComponentModel;
using Tedd.TUI.Tests.TestInfrastructure;

namespace Tedd.TUI.Tests;

/// <summary>
/// RatingControl driven by clicks, hover and keys inside XAML pages, with its Value bound to
/// other elements and to a view model.
/// </summary>
public class RatingControlTests
{
    private const string X = "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";

    private const string PageXaml = @"
<StackPanel " + X + @">
  <RatingControl x:Name='Stars' />
  <TextBlock x:Name='Echo' Text='{Binding Value, ElementName=Stars}' />
</StackPanel>";

    private sealed class PageController
    {
        public RatingControl Stars = null!;
        public TextBlock Echo = null!;
    }

    private static (PageController Page, ControlTestHost Host) CreatePage(string xaml = PageXaml)
    {
        var page = new PageController();
        var host = new ControlTestHost(XamlLoader.Load(xaml, page), 20, 4);
        host.RenderFrame();
        return (page, host);
    }

    private static string Stars(VirtualBuffer frame, int count = 5) => ControlTestHost.Row(frame, 0)[..count];

    [Fact]
    public void ANewControl_ShowsFiveEmptyStars()
    {
        var (page, host) = CreatePage();

        var frame = host.RenderFrame();

        Assert.Equal("☆☆☆☆☆", Stars(frame));
        Assert.Equal(0, page.Stars.Value);
        Assert.Equal("0", page.Echo.Text);
    }

    [Fact]
    public void ClickingAStar_RatesUpToIt_AndTheBindingFollows()
    {
        using var _ = ThemeManager.BeginScope(TuiThemes.Dark);
        var (page, host) = CreatePage();

        host.Click(2, 0);
        var frame = host.RenderFrame();

        Assert.Equal(3, page.Stars.Value);
        Assert.Equal("★★★☆☆", Stars(frame));
        Assert.Equal(page.Stars.StarColor, frame.GetPixel(0, 0).Foreground);
        Assert.Equal(page.Stars.EmptyStarColor, frame.GetPixel(4, 0).Foreground);
        Assert.Equal("3", page.Echo.Text);
        Assert.StartsWith("3", ControlTestHost.Row(frame, 1));
    }

    [Fact]
    public void ClickingTheCurrentRating_ClearsIt()
    {
        var (page, host) = CreatePage();
        host.Click(2, 0);

        host.Click(2, 0);

        Assert.Equal(0, page.Stars.Value);
        Assert.Equal("☆☆☆☆☆", Stars(host.RenderFrame()));
    }

    [Fact]
    public void WithClearingOff_ClickingTheCurrentRatingKeepsIt()
    {
        var (page, host) = CreatePage();
        page.Stars.IsClearEnabled = false;
        host.Click(2, 0);

        host.Click(2, 0);

        Assert.Equal(3, page.Stars.Value);
    }

    [Fact]
    public void TheKeyboard_RaisesLowersClearsAndJumps()
    {
        var (page, host) = CreatePage();
        page.Stars.Focus();

        host.PressKey(ConsoleKey.RightArrow);
        host.PressKey(ConsoleKey.RightArrow);
        Assert.Equal(2, page.Stars.Value);

        host.PressKey(ConsoleKey.End);
        Assert.Equal(5, page.Stars.Value);

        host.PressKey(ConsoleKey.RightArrow);
        Assert.Equal(5, page.Stars.Value);

        host.PressKey(ConsoleKey.LeftArrow);
        Assert.Equal(4, page.Stars.Value);

        host.PressKey(ConsoleKey.D2, '2');
        Assert.Equal(2, page.Stars.Value);

        host.PressKey(ConsoleKey.D9, '9');
        Assert.Equal(5, page.Stars.Value);

        host.PressKey(ConsoleKey.Home);
        Assert.Equal(0, page.Stars.Value);

        host.PressKey(ConsoleKey.LeftArrow);
        Assert.Equal(0, page.Stars.Value);
        Assert.Equal("0", page.Echo.Text);
    }

    [Fact]
    public void Hovering_PreviewsTheRatingUnderThePointer_WithoutChangingIt()
    {
        using var _ = ThemeManager.BeginScope(TuiThemes.Dark);
        var (page, host) = CreatePage();
        page.Stars.Value = 1;

        host.MouseMove(3, 0);
        var frame = host.RenderFrame();

        Assert.Equal("★★★★☆", Stars(frame));
        Assert.Equal(page.Stars.HoverStarColor, frame.GetPixel(0, 0).Foreground);
        Assert.Equal(1, page.Stars.Value);

        host.MouseMove(3, 3);
        frame = host.RenderFrame();

        Assert.Equal("★☆☆☆☆", Stars(frame));
        Assert.Equal(page.Stars.StarColor, frame.GetPixel(0, 0).Foreground);
    }

    [Fact]
    public void AReadOnlyControl_IgnoresClicksKeysAndHover()
    {
        var (page, host) = CreatePage();
        page.Stars.Value = 2;
        page.Stars.IsReadOnly = true;
        page.Stars.Focus();

        host.Click(4, 0);
        host.PressKey(ConsoleKey.End);
        host.MouseMove(4, 0);

        Assert.Equal(2, page.Stars.Value);
        Assert.Equal("★★☆☆☆", Stars(host.RenderFrame()));
    }

    private sealed class OrderController
    {
        public RatingControl A = null!;
        public RatingControl B = null!;
    }

    [Fact]
    public void ValueAndMaxRatingInXaml_WorkInEitherOrder()
    {
        const string xaml = @"
<StackPanel " + X + @">
  <RatingControl x:Name='A' Value='7' MaxRating='10' />
  <RatingControl x:Name='B' MaxRating='10' Value='7' />
</StackPanel>";
        var page = new OrderController();
        var host = new ControlTestHost(XamlLoader.Load(xaml, page), 20, 2);

        var frame = host.RenderFrame();

        Assert.Equal(7, page.A.Value);
        Assert.Equal(7, page.B.Value);
        Assert.Equal("★★★★★★★☆☆☆", ControlTestHost.Row(frame, 0)[..10]);
    }

    [Fact]
    public void LoweringMaxRating_ClampsTheValue_AndRaisingItAgainRestoresIt()
    {
        var rating = new RatingControl { Value = 4 };
        int changes = 0;
        rating.ValueChanged += (_, _) => changes++;

        rating.MaxRating = 3;
        Assert.Equal(3, rating.Value);
        Assert.Equal(1, changes);

        rating.MaxRating = 5;
        Assert.Equal(4, rating.Value);
        Assert.Equal(2, changes);
    }

    private sealed class Review : INotifyPropertyChanged
    {
        private int _stars;

        public int Stars
        {
            get => _stars;
            set
            {
                _stars = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Stars)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [Fact]
    public void Value_BindsTwoWayToTheDataContext()
    {
        const string xaml = @"
<StackPanel " + X + @">
  <RatingControl x:Name='Stars' Value='{Binding Stars}' />
</StackPanel>";
        var page = new PageController();
        var root = XamlLoader.Load(xaml, page);
        var review = new Review { Stars = 2 };
        root.DataContext = review;
        var host = new ControlTestHost(root, 20, 2);

        Assert.Equal("★★☆☆☆", Stars(host.RenderFrame()));

        host.Click(4, 0);
        Assert.Equal(5, review.Stars);

        review.Stars = 1;
        Assert.Equal(1, page.Stars.Value);
        Assert.Equal("★☆☆☆☆", Stars(host.RenderFrame()));
    }
}
