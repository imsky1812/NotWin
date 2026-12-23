using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Core.Widgets;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// Tic-tac-toe (Plan 9, user 2026-11-21): you are X (red dots), the shell is O (white dots), on a dotted 3×3 grid.
/// Click a square; the shell answers after 350 ms. At the end the winning line blinks; the next click starts a new
/// game, and who opens alternates. The score is saved.
/// </summary>
public sealed class TicTacToeWidget : IDesktopWidget
{
    private readonly TicTacToe _game = new();
    private readonly Random _rng = new();
    private readonly Func<GameScore> _score;
    private readonly Action<GameScore> _saveScore;
    private readonly DispatcherTimer _think = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly DispatcherTimer _blink = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private TicTacToeBoard? _board;
    private Border? _host;
    private Face? _face;
    private WidgetSize _size;
    private bool _shellOpensNext = true; // you open the first game
    private string _mode = "ai";          // "ai" = vs Nothing, "two" = two players on this PC (user 2026-11-27)
    private char _turn = 'X';             // whose turn in two-player mode
    private bool _startX = true;          // who opens the next two-player game (alternates)
    private int _blinks;

    public TicTacToeWidget(Func<GameScore> score, Action<GameScore> saveScore)
    {
        _score = score;
        _saveScore = saveScore;
        _think.Tick += (_, _) => { _think.Stop(); ShellTurn(); };
        _blink.Tick += (_, _) =>
        {
            if (_board is null || ++_blinks > 6) { _blink.Stop(); if (_board is not null) _board.Dim = false; return; }
            _board.Dim = !_board.Dim;
        };
    }

    public WidgetKind Kind => WidgetKind.TicTacToe;

    // The opponent: the shell, or a second player on this PC (edit mode choice). Switching starts a fresh game.
    public void Configure(WidgetConfig? config)
    {
        var mode = config?.Choice == "two" ? "two" : "ai";
        if (mode == _mode) return;
        _mode = mode;
        _think.Stop();
        _blink.Stop();
        _game.Reset(shellFirst: false, _rng);
        _turn = 'X';
        _startX = true;
        _shellOpensNext = true;
        if (_board is not null) { _board.Dim = false; Paint(); }
    }

    public FrameworkElement Build(WidgetSize size)
    {
        _board = new TicTacToeBoard(_game) { Cursor = Cursors.Hand };
        Theme.Plate.SetPressable(_board, false); // a click plays the square under the pointer
        _board.CellClicked += OnCell;
        _host = new Border();
        _face = null;
        _size = size;
        Paint();
        return _host;
    }

    private void OnCell(int cell)
    {
        if (_think.IsEnabled) return; // the shell is thinking
        if (_game.Over)
        {
            _blink.Stop();
            if (_board is not null) _board.Dim = false;
            if (_mode == "two")
            {
                _game.Reset(shellFirst: false, _rng);
                _startX = !_startX;
                _turn = _startX ? 'X' : 'O';
            }
            else
            {
                _game.Reset(_shellOpensNext, _rng);
                _shellOpensNext = !_shellOpensNext;
            }
            Paint();
            return;
        }
        if (_mode == "two")
        {
            if (!_game.Place(cell, _turn)) return;
            _turn = _turn == 'X' ? 'O' : 'X';
            Paint();
            if (_game.Over) Finished();
            return;
        }
        if (!_game.Play(cell)) return;
        Paint();
        if (_game.Over) Finished();
        else _think.Start();
    }

    private void ShellTurn()
    {
        _game.ShellMove(_rng);
        Paint();
        if (_game.Over) Finished();
    }

    private void Finished()
    {
        var s = _score();
        s = _game.Winner switch { 'X' => s with { You = s.You + 1 }, 'O' => s with { Shell = s.Shell + 1 }, _ => s with { Draws = s.Draws + 1 } };
        try { _saveScore(s); }
        catch (Exception e) { Log.Error("saving the tic-tac-toe score failed", e); }
        _blinks = 0;
        if (_game.Line is not null) _blink.Start();
        Paint();
    }

    private void Paint()
    {
        if (_host is null || _board is null) return;
        _board.InvalidateVisual();
        _face?.Children.Remove(_board); // the board stays the same element: it takes the clicks and blinks
        var two = _mode == "two";
        var status = !_game.Over
            ? two ? $"{_turn} to play" : _think.IsEnabled ? "Thinking…" : "Your turn"
            : _game.Winner switch
            {
                'X' => two ? "X wins · tap" : "You win · tap",
                'O' => two ? "O wins · tap" : "Nothing wins · tap",
                _ => "Draw · tap",
            };
        var s = _score();
        string x = s.You.ToString(CultureInfo.InvariantCulture), o = s.Shell.ToString(CultureInfo.InvariantCulture);
        var (left, right) = two ? ("X", "O") : ("You", "PC");
        var f = _face = Face.Card(_size);
        TextBlock tally;
        if (_size.W >= 3)
        {
            f.Dots(x, 24, 22, 4.4, 1.5, max: 74);
            f.Label(left, 24 + Math.Min(74, Face.DotsWidth(x, 4.4, 1.5)) + 11, 58, size: 13);
            f.Dots(o, 408, 22, 4.4, 1.5, at: At.End, max: 74);
            tally = f.Label(right, 408 - Math.Min(74, Face.DotsWidth(o, 4.4, 1.5)) - 11, 58, null, At.End, 13);
            f.Text(status, 216, 47, 20, FontWeights.Medium, at: At.Middle);
            (_board.Width, _board.Height) = (330, 330);
            f.Put(_board, 51, 80);
        }
        else
        {
            f.Label(status, 20, 34, WidgetTheme.Text, size: 12);
            tally = f.Label($"{left} {x}  {right} {o}", 264, 34, null, At.End, 12);
            (_board.Width, _board.Height) = (214, 214);
            f.Put(_board, 35, 52);
        }
        tally.ToolTip = string.Create(CultureInfo.InvariantCulture, $"{s.Draws} drawn");
        _host.Child = f;
    }

    public void Dispose()
    {
        _think.Stop();
        _blink.Stop();
    }
}

/// <summary>The board: dotted grid lines, X a cross of dots and O a ring of dots in the text colour; the winning line is red.</summary>
public sealed class TicTacToeBoard(TicTacToe game) : FrameworkElement
{
    private static Brush GridBrush => WidgetTheme.Unlit;
    private bool _dim;

    public event Action<int>? CellClicked;

    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() =>
        new Theme.Reading.WordsPeer(this, () => "Board: " + string.Join(", ", game.Cells.Chunk(3).Select(row => string.Join(" ", row.Select(c => c == '.' ? "empty" : c.ToString())))));

    /// <summary>The winning line's blink: its marks drawn faint.</summary>
    public bool Dim
    {
        get => _dim;
        set { _dim = value; InvalidateVisual(); }
    }

    private (double Size, double Left, double Top) Square()
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        return (size, (ActualWidth - size) / 2, (ActualHeight - size) / 2);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        var (size, left, top) = Square();
        if (size <= 0) return;
        var p = e.GetPosition(this);
        int col = (int)((p.X - left) / (size / 3)), row = (int)((p.Y - top) / (size / 3));
        if (col is < 0 or > 2 || row is < 0 or > 2) return;
        e.Handled = true;
        CellClicked?.Invoke(row * 3 + col);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var (size, left, top) = Square();
        if (size <= 0) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight)); // the whole area takes clicks
        var cell = size / 3;
        // Dotted grid lines between the squares.
        for (var k = 1; k <= 2; k++)
            for (var i = 0; i <= 26; i++)
            {
                var t = i * size / 26;
                dc.DrawEllipse(GridBrush, null, new Point(left + k * cell, top + t), 1.1, 1.1);
                dc.DrawEllipse(GridBrush, null, new Point(left + t, top + k * cell), 1.1, 1.1);
            }
        var line = game.Line ?? [];
        for (var i = 0; i < 9; i++)
        {
            var c = game.Cells[i];
            if (c == '.') continue;
            var brush = !line.Contains(i) ? WidgetTheme.Text : _dim ? GridBrush : TileChrome.Accent;
            double cx = left + (i % 3 + 0.5) * cell, cy = top + (i / 3 + 0.5) * cell, p = cell * 0.118, r = cell * 0.045;
            void Mark(double x, double y) => dc.DrawEllipse(brush, null, new Point(x, y), r, r);
            if (c == 'X')
                for (var k = -2; k <= 2; k++)
                {
                    Mark(cx + k * p, cy + k * p);
                    if (k != 0) Mark(cx + k * p, cy - k * p);
                }
            else
                for (var k = 0; k < 12; k++)
                {
                    var (x, y) = Face.Polar(cx, cy, p * 2.2, k * 30);
                    Mark(x, y);
                }
        }
    }
}
