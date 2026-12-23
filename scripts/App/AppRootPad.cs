using Godot;
using SubTerra.Core.Board;
using SubTerra.Core.Explorers;
using SubTerra.Core.Game;
using SubTerra.Core.Setup;
using SubTerra.Presentation;

namespace SubTerra.App;

/// <summary>
/// The table from a gamepad. There is no pointer: one card of the hand is always put
/// forward, one of the lit cells always aimed at, and the cross goes from one to the next.
/// What is then played goes through the same presses and clicks as from the mouse.
/// </summary>
public partial class AppRoot
{
    /// <summary>How long Y is held to end the turn: a turn ended by accident is a die rolled.</summary>
    private const double EndTurnHold = 0.5;

    /// <summary>Degrees a second, the right stick all the way over.</summary>
    private const float LookSpeed = 170f;

    /// <summary>Metres a second.</summary>
    private const float PanSpeed = 9f;

    /// <summary>How much of the zoom's range a second, a trigger all the way down.</summary>
    private const float ZoomSpeed = 1.3f;

    /// <summary>The card put forward, and whose hand it was in.</summary>
    private Card _chosen = Card.Move;

    private ExplorerId? _chosenFor;

    /// <summary>The card that was in hand when the aim was last seen to.</summary>
    private Card? _aimedWith;

    /// <summary>How long Y has been held, while it is.</summary>
    private double? _endingTurn;

    /// <summary>The card put forward — for the dev tools that play with a pad.</summary>
    internal Card Chosen => _chosen;

    /// <summary>Whether the pad has something to play here.</summary>
    private bool PadPlays => Pad.InUse && _table.Begun && !Game.IsOver && Mine;

    private void ListenToPad()
    {
        Pad.Changed += OnPadChanged;
        Pad.Stepped += OnPadStep;
    }

    private void LeavePad()
    {
        Pad.Changed -= OnPadChanged;
        Pad.Stepped -= OnPadStep;
    }

    public override void _Process(double delta)
    {
        if (!Pad.InUse || Pad.IsBusy || !_table.Begun)
        {
            LetGoOfTurn();
            return;
        }

        var stick = Pad.RightStick;

        if (stick != Vector2.Zero)
        {
            // Squared: a little push is for looking closely.
            var push = stick * stick.Length() * (float)delta;
            _view.Look(push * LookSpeed);
            _view.Pan(push * PanSpeed);
        }

        if (Pad.Triggers != 0f)
        {
            _view.Zoom(Pad.Triggers * ZoomSpeed * (float)delta);
        }

        if (_endingTurn is { } held)
        {
            _endingTurn = held + delta;

            if (_endingTurn >= EndTurnHold)
            {
                LetGoOfTurn();
                PressCard(Card.EndTurn);
            }
        }
    }

    private void OnPad(InputEventJoypadButton button)
    {
        if (!button.Pressed)
        {
            if (button.ButtonIndex == JoyButton.Y && _endingTurn is not null)
            {
                LetGoOfTurn();
                Say("Garde le bouton enfoncé pour finir le tour.");
            }

            return;
        }

        // Something is laid over the table: the pad is walking through it, and all that
        // is left here is to close it with the button that opened it.
        if (Pad.IsBusy)
        {
            if (button.ButtonIndex == JoyButton.Start && _hud.MenuOpen)
            {
                ToggleMenu();
            }
            else if (button.ButtonIndex == JoyButton.Back && _hud.HelpOpen)
            {
                _hud.ToggleHelp();
            }

            return;
        }

        switch (button.ButtonIndex)
        {
            case JoyButton.Start:
                ToggleMenu();
                break;

            case JoyButton.Back:
                _hud.ToggleHelp();
                break;

            case JoyButton.X:
                ToggleView();
                break;

            case JoyButton.B when _hand.Armed is not null:
                Disarm();
                break;

            case JoyButton.B when _view.Inside:
                ToggleView();
                break;

            case JoyButton.A when PadPlays:
                Confirm();
                break;

            case JoyButton.LeftShoulder when PadPlays:
                GoThrough(-1);
                break;

            case JoyButton.RightShoulder when PadPlays:
                GoThrough(1);
                break;

            case JoyButton.Y when PadPlays && _hand.HasRoute:
                PressCard(Card.Run);
                break;

            case JoyButton.Y when PadPlays && Game.Pending is null:
                _endingTurn = 0;
                _hud.ShowEndingTurn(true);
                break;
        }
    }

    /// <summary>A: the answer on show, the cell aimed at, or the card put forward.</summary>
    private void Confirm()
    {
        if (Game.Pending is not null)
        {
            _table.Submit(new Decide(_option));
            return;
        }

        if (_hand.Armed is not null)
        {
            // Looking around in first person can leave the crosshair on nothing: a card is
            // not spent for that.
            if (_view.Aim is { } cell && _hand.Targets.ContainsKey(cell))
            {
                ClickOn(cell);
            }
            else
            {
                Say("Vise une case éclairée.");
            }

            return;
        }

        if (_hand.IsPlayable(_chosen))
        {
            PressCard(_chosen);
        }
        else
        {
            Say("Rien à faire avec cette carte pour l'instant.");
        }
    }

    private void OnPadStep(Direction push)
    {
        if (!PadPlays)
        {
            return;
        }

        if (Game.Pending is null && _hand.Armed is not null)
        {
            AimToward(push);
        }
        else if (Game.Pending is not null || push is Direction.East or Direction.West)
        {
            GoThrough(push is Direction.East or Direction.South ? 1 : -1);
        }
    }

    /// <summary>The next lit cell that way on the screen.</summary>
    private void AimToward(Direction push)
    {
        var lit = _hand.Targets.Keys.ToList();
        var from = _view.Aim is { } aim && lit.Contains(aim) ? aim : Game.Explorers[Due.Value].Cell;

        if (Pointing.Toward(lit, from, push.Rotate((int)_view.Up)) is { } cell)
        {
            _view.Seek(cell);
        }
    }

    /// <summary>
    /// The next answer or the next card, either way round. Cards with nothing to do are
    /// passed over — but for the abilities, which are worth reading at any time.
    /// </summary>
    private void GoThrough(int way)
    {
        if (Game.Pending is not null)
        {
            Turn(way);
            return;
        }

        if (_hand.Armed is not null)
        {
            Disarm();
        }

        var dealt = Dealt();
        var at = dealt.IndexOf(_chosen);

        for (var i = 1; i <= dealt.Count; i++)
        {
            var next = dealt[(((at + way * i) % dealt.Count) + dealt.Count) % dealt.Count];

            if (WorthAStop(next))
            {
                _chosen = next;
                break;
            }
        }

        _hud.Choose(_chosen);
        Audio.Instance?.Play("ui_card", -14f);
    }

    /// <summary>The cards on the table, in the order they are held.</summary>
    private List<Card> Dealt() =>
    [
        .. ActionCards.All.Select(info => info.Card),
        .. new[] { Card.FirstAbility, Card.SecondAbility }.Where(card => _hand.AbilityIn(card) is not null),
    ];

    private bool WorthAStop(Card card) => _hand.IsPlayable(card) || _hand.AbilityIn(card) is not null;

    /// <summary>
    /// Puts a card forward and an aim on the board that still make sense, after anything
    /// that changed either: whoever's turn it is starts on the first card they can play, a
    /// card taken in hand aims at the closest cell it lights.
    /// </summary>
    private void SettlePad()
    {
        var armed = _hand.Armed;
        var before = _aimedWith;
        _aimedWith = armed;

        if (!PadPlays || Game.Pending is not null)
        {
            _hud.Choose(null);

            if (PadPlays)
            {
                AimAtAnswer();
            }

            return;
        }

        if (armed is { } card)
        {
            _chosen = card;
            var here = Game.Explorers[Due.Value].Cell;

            // The way out is for good: it is aimed at on purpose or not at all.
            var lit = _hand.Targets.Keys.Where(cell => cell != TempleSetup.EntranceExit).ToList();

            // Midway through Courir or Ordonner, from the cell just clicked.
            var from = before == card ? _view.Aim ?? here : here;

            if (_view.Aim is not { } aim || !lit.Contains(aim))
            {
                if (Pointing.Nearest(lit, from) is { } cell)
                {
                    _view.Seek(cell);
                }
                else if (!_view.Inside)
                {
                    _view.AimAt(null);
                }
            }
        }
        else
        {
            if (_chosenFor != Due || !WorthAStop(_chosen))
            {
                _chosen = Dealt().Cast<Card?>().FirstOrDefault(candidate => _hand.IsPlayable(candidate!.Value)) ?? Card.EndTurn;
            }

            if (!_view.Inside)
            {
                _view.AimAt(null);
            }
        }

        _chosenFor = Due;
        _hud.Choose(_chosen);
    }

    /// <summary>The answer on show stands out on the board, where it is about a cell.</summary>
    private void AimAtAnswer()
    {
        if (Pad.InUse && Game.Pending?.Options[_option].Cell is { } cell)
        {
            _view.Seek(cell);
        }
    }

    private void LetGoOfTurn()
    {
        if (_endingTurn is not null)
        {
            _endingTurn = null;
            _hud.ShowEndingTurn(false);
        }
    }

    /// <summary>The other one was picked up: the same table, told in its own signs. The
    /// board is left alone, it may be in the middle of showing something.</summary>
    private void OnPadChanged()
    {
        ShowHud();
        SettlePad();

        if (_hud.HelpOpen)
        {
            _hud.ToggleHelp();
            _hud.ToggleHelp();
        }
    }
}
