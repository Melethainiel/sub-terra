using Godot;
using SubTerra.Core.Explorers;
using SubTerra.Core.Game;
using SubTerra.Core.Seating;
using SubTerra.Presentation;

namespace SubTerra.App;

/// <summary>
/// Where a party is put together: alone, or with others over the network. The host
/// owns the truth — claims are asked of it, and it hands the agreed party back to
/// everyone before the temple opens. Which door of the accueil it was opened by
/// (<see cref="Session.RequestedMode"/>) decides whether the host/join row shows at
/// all — a solo table has no one to host or join.
/// </summary>
public partial class Lobby : Control
{
    /// <summary>Whether this machine is hosting or trying to join, in Coop mode.
    /// Purely a display choice until a button is actually pressed — <see
    /// cref="Session.LobbyMode.Solo"/> never touches either.</summary>
    private enum NetMode
    {
        Host,
        Join,
    }

    private readonly List<Seat> _party = [];
    private readonly List<ExplorerSheet> _roster = [.. ExplorerRoster.All];

    private Session.LobbyMode _mode;
    private NetMode _netMode = NetMode.Host;
    private int _focus;
    private int _difficultyIndex = (int)Difficulty.Normal;
    private string _seedText = "";
    private string _addressText = "127.0.0.1";

    /// <summary>Whether a link has been opened at all. Before that, everything is local.</summary>
    private bool _online;

    private Control _netModeRow = null!;
    private Label _statusLabel = null!;
    private Control _joinField = null!;
    private LineEdit _addressInput = null!;
    private GridContainer _rosterGrid = null!;
    private Container _sheetHolder = null!;
    private VBoxContainer _partyList = null!;
    private Control _difficultyRow = null!;
    private LineEdit _seedInput = null!;
    private Button _startButton = null!;
    private Label _hintLabel = null!;
    private Label _rosterNote = null!;

    public override void _Ready()
    {
        _mode = Session.RequestedMode;
        Audio.Instance?.Menu();
        _seedInput = new LineEdit();
        _addressInput = new LineEdit();

        BuildLayout();

        Multiplayer.PeerConnected += WelcomePeer;
        Multiplayer.PeerDisconnected += SeeOffPeer;
        Multiplayer.ConnectedToServer += OnConnected;
        Multiplayer.ConnectionFailed += OnConnectionFailed;
        Multiplayer.ServerDisconnected += OnHostGone;

        NameControls();
        Pad.Changed += NameControls;
        Pad.Offer(this, GoHome, () => _rosterGrid.GetChildren().OfType<Control>().ElementAtOrDefault(_focus));

        // Both branches end by calling Refresh() themselves — there is no bare
        // "nothing has happened yet" state to draw on top of.
        if (_mode == Session.LobbyMode.Solo)
        {
            PlayAlone();
        }
        else
        {
            Host();
        }
    }

    // ---------------------------------------------------------------- the link

    private void PlayAlone()
    {
        Drop();
        _online = false;
        Note("Partie solo — prends au moins trois Explorateurs.");
        Refresh();
    }

    private void Host()
    {
        Drop();

        var peer = new ENetMultiplayerPeer();
        var error = peer.CreateServer(Session.Port, ExplorerRoster.LargestParty);

        if (error is not Error.Ok)
        {
            Note($"Impossible d'ouvrir le port {Session.Port} : {error}");
            Refresh();
            return;
        }

        Multiplayer.MultiplayerPeer = peer;
        _online = true;
        Note($"En attente de joueurs sur le port {Session.Port} — ouverture du port sur la box…");
        Refresh();
        OpenToTheWorld(peer);
    }

    /// <summary>
    /// Has the router let friends from outside in, then says what address to give them.
    /// The host is already open on the local network meanwhile.
    /// </summary>
    private async void OpenToTheWorld(ENetMultiplayerPeer peer)
    {
        if (Net.Instance is not { } net)
        {
            return;
        }

        var port = Session.Port;
        var forwarding = await net.Forward(port);

        // Gone back to the menu, or hosting afresh, while the router was answering.
        if (!IsInstanceValid(this) || Multiplayer.MultiplayerPeer != peer)
        {
            return;
        }

        if (forwarding.Problem is { } problem)
        {
            Note($"En attente de joueurs sur le port {port}. Hors réseau local, ça risque de bloquer : {problem}.");
            return;
        }

        if (forwarding.Address is { } address)
        {
            DisplayServer.ClipboardSet(address);
            Note($"Port ouvert. Adresse à donner à tes amis : {address} (copiée).");
        }
        else
        {
            Note($"Port {port} ouvert sur la box. En attente de joueurs…");
        }
    }

    private void Join()
    {
        Drop();

        // A player joining has nothing to open to the world.
        Net.Instance?.Unforward();

        var peer = new ENetMultiplayerPeer();
        var error = peer.CreateClient(_addressText.Trim(), Session.Port);

        if (error is not Error.Ok)
        {
            Note($"Connexion impossible : {error}");
            Refresh();
            return;
        }

        Multiplayer.MultiplayerPeer = peer;
        _online = true;
        Note($"Connexion à {_addressText.Trim()}…");
        Refresh();
    }

    /// <summary>Closes any existing link, so a second click starts from a clean slate.</summary>
    private void Drop()
    {
        Multiplayer.MultiplayerPeer = null;
        _party.Clear();
        _online = false;
    }

    /// <summary>The lobby is gone once the table opens; so are its ears on the network,
    /// which would otherwise go on answering from a freed node.</summary>
    public override void _ExitTree()
    {
        Multiplayer.PeerConnected -= WelcomePeer;
        Multiplayer.PeerDisconnected -= SeeOffPeer;
        Multiplayer.ConnectedToServer -= OnConnected;
        Multiplayer.ConnectionFailed -= OnConnectionFailed;
        Multiplayer.ServerDisconnected -= OnHostGone;
        Pad.Changed -= NameControls;
    }

    private bool IsHost => !_online || Multiplayer.IsServer();

    private long Me => _online ? Multiplayer.GetUniqueId() : Seat.HostPeer;

    private void WelcomePeer(long peer)
    {
        if (IsHost)
        {
            Note($"Un joueur rejoint la table ({peer}).");
            Publish();
        }
    }

    private void SeeOffPeer(long peer)
    {
        if (!IsHost)
        {
            return;
        }

        // Their Explorers go back on the table rather than staying claimed by a ghost.
        _party.RemoveAll(seat => seat.Peer == peer);
        Note($"Un joueur quitte la table ({peer}).");
        Publish();
    }

    private void OnConnected() => Note("Connecté. Choisis tes Explorateurs.");

    private void OnConnectionFailed()
    {
        Drop();
        Note("L'hôte n'a pas répondu.");
        Refresh();
    }

    private void OnHostGone()
    {
        Drop();
        Note("L'hôte a fermé la table.");
        Refresh();
    }

    // ------------------------------------------------------------- the choices

    internal void Take(string sheetId)
    {
        if (IsHost)
        {
            Claim(sheetId, Me);
            return;
        }

        RpcId(Seat.HostPeer, nameof(AskClaim), sheetId);
    }

    /// <summary>
    /// A claim, settled by the host. Taking an Explorer you already hold gives them
    /// back — one gesture for both, since a claimed card is either yours or not yours.
    /// </summary>
    private void Claim(string sheetId, long peer)
    {
        if (ExplorerRoster.Find(sheetId) is null)
        {
            return;
        }

        if (_party.FirstOrDefault(seat => seat.SheetId == sheetId) is { } taken)
        {
            if (taken.Peer == peer)
            {
                _party.Remove(taken);
                Publish();
            }

            return;
        }

        if (_party.Count < ExplorerRoster.LargestParty)
        {
            _party.Add(new Seat(sheetId, peer));
            Publish();
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void AskClaim(string sheetId) => Claim(sheetId, Multiplayer.GetRemoteSenderId());

    /// <summary>The host's table is the table: it is sent out whole after every change.</summary>
    private void Publish()
    {
        if (_online && IsHost)
        {
            Rpc(nameof(SyncTable), Seat.Encode(_party), _difficultyIndex, _seedText);
        }

        Refresh();
    }

    [Rpc(CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SyncTable(string party, int difficulty, string seed)
    {
        _party.Clear();
        _party.AddRange(Seat.Decode(party));
        _difficultyIndex = difficulty;
        _seedText = seed;
        Refresh();
    }

    // --------------------------------------------------------------- the start

    private void Start()
    {
        if (_party.Count < ExplorerRoster.SmallestParty)
        {
            Note($"Il faut au moins {ExplorerRoster.SmallestParty} Explorateurs.");
            return;
        }

        var seed = ulong.TryParse(_seedText.Trim(), out var chosen)
            ? chosen
            : (ulong)Random.Shared.NextInt64(1, long.MaxValue);

        if (_online)
        {
            Rpc(nameof(Enter), Seat.Encode(_party), _difficultyIndex, seed.ToString());
        }

        Enter(Seat.Encode(_party), _difficultyIndex, seed.ToString());
    }

    /// <summary>
    /// Everyone writes down the same table and walks into the same temple. Nothing of
    /// the game itself travels: the same seed and the same party rebuild it locally.
    /// </summary>
    [Rpc(CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Enter(string party, int difficulty, string seed)
    {
        var seats = Seat.Decode(party);
        var value = ulong.TryParse(seed, out var parsed) ? parsed : 42;

        if (_online)
        {
            Session.Online(seats, value, (Difficulty)difficulty, Me);
        }
        else
        {
            Session.Solo(seats.Select(seat => seat.SheetId), value, (Difficulty)difficulty);
        }

        GetTree().ChangeSceneToFile("res://scenes/app/Main.tscn");
    }

    private void Note(string message)
    {
        if (_statusLabel is not null)
        {
            _statusLabel.Text = message;
        }
    }

    private string Who(long peer) =>
        peer == Me ? "— à toi" : $"— joueur {peer}";

    private static string Say(Domain domain) => domain switch
    {
        Domain.Scout => "Éclaireur",
        Domain.Connector => "Connecteur",
        Domain.Defender => "Défenseur",
        Domain.Support => "Appui",
        _ => domain.ToString(),
    };

    private static string Say(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Beginner => "Débutant",
        Difficulty.Normal => "Normal",
        Difficulty.Advanced => "Avancé",
        Difficulty.Expert => "Expert",
        _ => difficulty.ToString(),
    };

    // ---------------------------------------------------------------- the view

    private void BuildLayout()
    {
        AddChild(Paper.Backdrop());

        var margin = new MarginContainer();
        margin.SetAnchorsPreset(LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 44);
        margin.AddThemeConstantOverride("margin_right", 44);
        margin.AddThemeConstantOverride("margin_top", 36);
        margin.AddThemeConstantOverride("margin_bottom", 36);
        AddChild(margin);

        var stage = new VBoxContainer();
        stage.AddThemeConstantOverride("separation", 14);
        margin.AddChild(stage);

        stage.AddChild(BuildHeader());

        stage.AddChild(BuildLinkRow());

        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 26);
        stage.AddChild(body);

        body.AddChild(BuildRoster());
        _sheetHolder = new MarginContainer { CustomMinimumSize = new Vector2(400f, 0f) };
        body.AddChild(_sheetHolder);
        body.AddChild(BuildRight());
    }

    private void GoHome()
    {
        Drop();
        GetTree().ChangeSceneToFile("res://scenes/app/Home.tscn");
    }

    /// <summary>How the roster is gone through: walking onto a face with the pad reads
    /// their sheet, where the mouse takes a click.</summary>
    private void NameControls() => _rosterNote.Text = Pad.InUse
        ? "Passe de l'un à l'autre pour lire sa fiche ; le bouton l'emmène ou le laisse."
        : "Un clic pour lire sa fiche, un second pour l'emmener ou le laisser.";

    private Control BuildHeader()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);

        var back = Paper.Link("‹ Accueil", GoHome, 22);

        var title = Paper.Title(_mode == Session.LobbyMode.Solo ? "Partie solo" : "Partie coopérative", 48, Paper.OnDark);

        row.AddChild(back);
        row.AddChild(title);
        return row;
    }

    /// <summary>The Héberger/Rejoindre row — Coop only. A solo table has nothing to
    /// host or join, so it is never even built into the tree for that mode.</summary>
    private Control BuildLinkRow()
    {
        var row = new HBoxContainer { Visible = _mode == Session.LobbyMode.Coop };
        row.AddThemeConstantOverride("separation", 16);

        _netModeRow = new MarginContainer();
        row.AddChild(_netModeRow);

        row.AddChild(BuildPortField());

        _joinField = BuildJoinField();
        row.AddChild(_joinField);

        row.AddChild(BuildStatusBanner());

        return row;
    }

    /// <summary>The port, for hosting and joining alike — the default one may be taken,
    /// or closed on the host's router.</summary>
    private Control BuildPortField()
    {
        var box = new HBoxContainer();
        box.AddThemeConstantOverride("separation", 6);

        var label = Paper.Title("Port", 20, Paper.OnDark);
        label.VerticalAlignment = VerticalAlignment.Center;

        var input = new LineEdit { Text = Session.Port.ToString(), CustomMinimumSize = new Vector2(84, 0), MaxLength = 5 };
        Paper.TextField(input);
        input.TextChanged += text =>
        {
            if (int.TryParse(text, out var port) && port is >= 1024 and <= 65535)
            {
                Session.Port = port;
            }
        };

        box.AddChild(label);
        box.AddChild(input);
        return box;
    }

    private Control BuildJoinField()
    {
        var box = new HBoxContainer { Visible = _netMode == NetMode.Join };
        box.AddThemeConstantOverride("separation", 8);

        _addressInput.Text = _addressText;
        _addressInput.PlaceholderText = "adresse de l'hôte";
        _addressInput.CustomMinimumSize = new Vector2(210, 0);
        Paper.TextField(_addressInput);
        _addressInput.TextChanged += text => _addressText = text;

        var join = Paper.Button("Rejoindre", Join, 20, Palette.Support.Lerp(Paper.Card, 0.3f));

        box.AddChild(_addressInput);
        box.AddChild(join);
        return box;
    }

    private Control BuildStatusBanner()
    {
        var panel = Paper.Sheet(16f, 6f, bg: Paper.CardSpine, border: Paper.Sienna, radius: 9f, lift: 3f);
        panel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _statusLabel = Paper.Text("", 17);
        _statusLabel.VerticalAlignment = VerticalAlignment.Center;
        _statusLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        panel.AddChild(_statusLabel);
        return panel;
    }

    /// <summary>Everybody who could come, all at once: a face each, in the colour of the seat
    /// they have taken.</summary>
    private Control BuildRoster()
    {
        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 10);
        col.AddChild(Paper.Title("Les Explorateurs", 30, Paper.OnDark));
        _rosterNote = Paper.Text("", 17, Paper.OnDark with { A = 0.8f });
        col.AddChild(_rosterNote);

        _rosterGrid = new GridContainer { Columns = 4, SizeFlagsVertical = SizeFlags.ExpandFill };
        _rosterGrid.AddThemeConstantOverride("h_separation", 14);
        _rosterGrid.AddThemeConstantOverride("v_separation", 14);
        col.AddChild(_rosterGrid);
        return col;
    }

    private Control BuildRight()
    {
        var panel = Paper.Sheet(24f, 20f, lift: 7f);
        panel.CustomMinimumSize = new Vector2(390f, 0f);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 12);
        panel.AddChild(col);

        var heading = Paper.Title("L'expédition", 30, Paper.Sienna);

        _partyList = new VBoxContainer { CustomMinimumSize = new Vector2(0, 90) };
        _partyList.AddThemeConstantOverride("separation", 6);

        var difficultyLabel = Paper.Title("Difficulté", 20);

        var difficultyHolder = new VBoxContainer();
        difficultyHolder.AddThemeConstantOverride("separation", 6);
        difficultyHolder.AddChild(difficultyLabel);
        _difficultyRow = new MarginContainer();
        difficultyHolder.AddChild(_difficultyRow);

        var seedLabel = Paper.Title("Graine", 20);

        _seedInput.PlaceholderText = "au hasard";
        Paper.TextField(_seedInput);
        _seedInput.TextChanged += text =>
        {
            _seedText = text;
            Publish();
        };

        var seedHolder = new VBoxContainer();
        seedHolder.AddThemeConstantOverride("separation", 6);
        seedHolder.AddChild(seedLabel);
        seedHolder.AddChild(_seedInput);

        _startButton = Paper.Button("Entrer dans le Temple", Start, 28, vertical: 11f);

        _hintLabel = Paper.Text("", 15, Paper.Ink with { A = 0.75f }, wrap: true);
        _hintLabel.HorizontalAlignment = HorizontalAlignment.Center;

        col.AddChild(heading);
        col.AddChild(_partyList);
        col.AddChild(Paper.Divider(vertical: false));
        col.AddChild(difficultyHolder);
        col.AddChild(seedHolder);

        var spacer = new Control { SizeFlagsVertical = SizeFlags.ExpandFill };
        col.AddChild(spacer);
        col.AddChild(_startButton);
        col.AddChild(_hintLabel);

        return panel;
    }

    /// <summary>
    /// Redraws everything that can change after a claim, a difficulty pick, a
    /// face looked at, or a link opening or closing. Rebuilt wholesale, the same way
    /// the HUD redraws its own party row after every command — there are never many
    /// pieces, and it keeps a stale claim from ever lingering on screen.
    /// </summary>
    private void Refresh()
    {
        RefreshLinkRow();
        RefreshRoster();
        RefreshPartyList();
        RefreshDifficulty();

        _seedInput.Text = _seedText;
        _seedInput.Editable = IsHost;

        var canStart = IsHost && _party.Count >= ExplorerRoster.SmallestParty;
        _startButton.Disabled = !canStart;
        Paper.Dress(_startButton, 28, canStart ? Palette.Step.Lerp(Paper.Card, 0.25f) : null, vertical: 11f);

        _hintLabel.Text = (_mode == Session.LobbyMode.Coop && !IsHost)
            ? "Seul l'hôte peut lancer l'expédition."
            : _party.Count < ExplorerRoster.SmallestParty
                ? $"Le premier Explorateur de la liste est Chef d'Expédition. Il en faut {ExplorerRoster.SmallestParty} au minimum — en solo, prends-en trois."
                : "Le premier Explorateur de la liste est Chef d'Expédition ; l'ordre de la liste est l'ordre du tour.";
    }

    private void RefreshLinkRow()
    {
        if (_mode == Session.LobbyMode.Solo)
        {
            return;
        }

        _joinField.Visible = _netMode == NetMode.Join;

        foreach (var child in _netModeRow.GetChildren())
        {
            child.QueueFree();
        }

        _netModeRow.AddChild(Paper.Segmented(["Héberger", "Rejoindre"], (int)_netMode, i =>
        {
            var chosen = (NetMode)i;

            if (chosen == _netMode)
            {
                return;
            }

            _netMode = chosen;

            if (_netMode == NetMode.Host)
            {
                Host();
            }
            else
            {
                Drop();
                Note($"Prêt à rejoindre {_addressText}…");
                Refresh();
            }
        }));
    }

    private void RefreshRoster()
    {
        foreach (var child in _rosterGrid.GetChildren().Concat(_sheetHolder.GetChildren()))
        {
            child.QueueFree();
        }

        for (var i = 0; i < _roster.Count; i++)
        {
            _rosterGrid.AddChild(BuildFace(i));
        }

        _sheetHolder.AddChild(BuildSheet(_roster[_focus]));
    }

    /// <summary>One face of the roster. The first click looks at them, the next one takes
    /// them along, or leaves them.</summary>
    private Control BuildFace(int index)
    {
        var sheet = _roster[index];
        var order = _party.FindIndex(seat => seat.SheetId == sheet.Id);
        var taken = order >= 0;
        var looked = index == _focus;

        var card = Paper.Sheet(8f, 8f,
            bg: taken ? Palette.SeatColor(order).Lerp(Paper.Card, 0.45f) : looked ? Paper.CardSpine : Paper.Card,
            border: looked ? Paper.Sienna : null,
            radius: 12f,
            lift: looked ? 8f : 4f);
        card.CustomMinimumSize = new Vector2(150f, 0f);
        card.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        card.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        card.MouseDefaultCursorShape = CursorShape.PointingHand;
        card.AddToGroup(Pad.Pressable);
        card.FocusEntered += () =>
        {
            if (_focus != index)
            {
                _focus = index;
                Refresh();
            }
        };
        card.GuiInput += input =>
        {
            if (input is not (InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }
                or InputEventJoypadButton { ButtonIndex: JoyButton.A, Pressed: true }))
            {
                return;
            }

            Audio.Instance?.Play("ui_card", -8f);

            if (looked)
            {
                Take(sheet.Id);
            }
            else
            {
                _focus = index;
                Refresh();
            }
        };

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 2);
        card.AddChild(col);

        var colour = taken ? Palette.SeatColor(order) : Palette.For(sheet.Domain).Lerp(new Color("8d7f86"), 0.5f);
        var portrait = Paper.Portrait(sheet.Id, colour, new Vector2(0f, 108f));
        col.AddChild(portrait);

        if (taken)
        {
            var badge = order == 0 ? (Control)Paper.Icon("leader", 38f) : Paper.KeyCap((order + 1).ToString(), 18);
            badge.Position = new Vector2(-8f, -8f);
            portrait.AddChild(badge);
        }

        // One line whatever the name, so every card of the grid is the same height.
        var name = Paper.Title(sheet.Name, sheet.Name.Length switch { > 20 => 13, > 16 => 16, _ => 20 });
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.VerticalAlignment = VerticalAlignment.Center;
        name.CustomMinimumSize = new Vector2(0f, 26f);
        name.ClipText = true;
        col.AddChild(name);

        var owner = taken && _mode == Session.LobbyMode.Coop ? Who(_party[order].Peer).TrimStart('—', ' ') : null;

        if (owner is not null)
        {
            var who = Paper.Text(owner, 14, Paper.Ink with { A = 0.8f });
            who.HorizontalAlignment = HorizontalAlignment.Center;
            who.CustomMinimumSize = new Vector2(0f, 18f);
            col.AddChild(who);
        }
        else
        {
            var hearts = Paper.Hearts(sheet.MaxHealth, sheet.MaxHealth, 16f);
            hearts.CustomMinimumSize = new Vector2(0f, 18f);
            col.AddChild(hearts);
        }

        LetClicksThrough(col);
        return card;
    }

    /// <summary>The sheet of whoever is being looked at: their miniature turning on its base,
    /// their domain, their hearts and what they alone can do.</summary>
    private Control BuildSheet(ExplorerSheet sheet)
    {
        var order = _party.FindIndex(seat => seat.SheetId == sheet.Id);
        var taken = order >= 0;
        var mine = taken && _party[order].Peer == Me;
        var colour = taken ? Palette.SeatColor(order) : Palette.For(sheet.Domain);

        var panel = Paper.Sheet(22f, 18f, lift: 7f);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        panel.AddChild(col);

        var name = Paper.Title(sheet.Name, sheet.Name.Length > 20 ? 27 : 34, Paper.Sienna);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(name);

        var facts = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        facts.AddThemeConstantOverride("separation", 12);
        var domain = Paper.Sheet(10f, 1f, bg: Palette.For(sheet.Domain).Lerp(Paper.Card, 0.35f), radius: 7f, lift: 0f);
        domain.AddChild(Paper.Title(Say(sheet.Domain), 17));
        facts.AddChild(domain);
        facts.AddChild(Paper.Hearts(sheet.MaxHealth, sheet.MaxHealth, 20f));
        col.AddChild(facts);

        var stage = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0f, 200f) };
        stage.AddThemeStyleboxOverride("panel", Paper.CardStyle(bg: colour.Lerp(new Color("4a3a48"), 0.45f), radius: 11f));
        stage.AddChild(Figurine(sheet.Id, taken ? colour : null));
        col.AddChild(stage);

        col.AddChild(BuildAbility(sheet.First));
        col.AddChild(BuildAbility(sheet.Second));

        var full = !taken && _party.Count >= ExplorerRoster.LargestParty;
        var offer = Paper.Button(
            taken ? (mine ? "Laisser au camp" : "Déjà pris") : full ? "L'expédition est complète" : "Emmener",
            () => Take(sheet.Id),
            24,
            taken ? null : Palette.Step.Lerp(Paper.Card, 0.25f));
        offer.Disabled = full || (taken && !mine);
        col.AddChild(offer);

        return panel;
    }

    /// <summary>Everything inside a card lets the mouse through to the card itself —
    /// a panel stops it by default, and a click on the portrait would go nowhere.</summary>
    private static void LetClicksThrough(Node node)
    {
        if (node is Control control)
        {
            control.MouseFilter = MouseFilterEnum.Ignore;
        }

        foreach (var child in node.GetChildren())
        {
            LetClicksThrough(child);
        }
    }

    /// <summary>The Explorer's own miniature, turning slowly on its base — the figure that
    /// will stand at the table, in the seat's colour once taken.</summary>
    private static Control Figurine(string sheetId, Color? seat)
    {
        var frame = new SubViewportContainer { Stretch = true, MouseFilter = MouseFilterEnum.Ignore };
        var view = new SubViewport { OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X };
        frame.AddChild(view);

        var figure = Miniature.Stand($"res://resources/models/figures/{sheetId}.glb", Miniature.ExplorerBase, seat, seat);
        figure.RotationDegrees = new Vector3(0f, -18f, 0f);
        view.AddChild(figure);
        var spin = figure.CreateTween().SetLoops();
        spin.TweenProperty(figure, "rotation:y", Mathf.Tau, 14f).AsRelative();

        Miniature.Studio(view);
        var camera = new Camera3D { Fov = 25f, Current = true };
        view.AddChild(camera);
        camera.LookAtFromPosition(new Vector3(0f, 1.5f, 5.1f), new Vector3(0f, 0.98f, 0f), Vector3.Up);

        return frame;
    }

    private static Control BuildAbility(Ability ability)
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 0);

        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 7);
        head.AddChild(Paper.Icon(ability.IsPassive ? "passive" : "ability", 24f));
        head.AddChild(Paper.Title(ability.Name, 21));
        var cost = Paper.Text(ability.Cost, 15, Paper.Sienna);
        cost.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(cost);
        box.AddChild(head);

        box.AddChild(Paper.Text(ability.Text, 16, wrap: true));
        return box;
    }

    private void RefreshPartyList()
    {
        foreach (var child in _partyList.GetChildren())
        {
            child.QueueFree();
        }

        // A line for every seat, taken or not: how many are still to be found is there to see.
        for (var index = 0; index < ExplorerRoster.LargestParty; index++)
        {
            _partyList.AddChild(index < _party.Count ? BuildSeat(_party[index], index) : BuildEmptySeat(index));
        }
    }

    private Control BuildSeat(Seat seat, int index)
    {
        var sheet = ExplorerRoster.Find(seat.SheetId)!;
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        row.AddChild(Paper.Portrait(sheet.Id, Palette.SeatColor(index), new Vector2(46f, 42f), 2f));

        var name = Paper.Title(sheet.Name, sheet.Name.Length > 18 ? 17 : 20);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        name.ClipText = true;
        row.AddChild(name);

        if (_mode == Session.LobbyMode.Coop)
        {
            row.AddChild(Paper.Text(Who(seat.Peer).TrimStart('—', ' '), 14, Paper.Ink with { A = 0.7f }));
        }

        if (index == 0)
        {
            row.AddChild(Paper.Icon("leader", 28f));
        }

        return row;
    }

    private static Control BuildEmptySeat(int index)
    {
        var row = new HBoxContainer { Modulate = Colors.White with { A = index < ExplorerRoster.SmallestParty ? 0.75f : 0.4f } };
        row.AddThemeConstantOverride("separation", 10);
        row.AddChild(Paper.Portrait(null, Paper.CardShade, new Vector2(46f, 42f), 2f));
        row.AddChild(Paper.Text(index < ExplorerRoster.SmallestParty ? "place à pourvoir" : "place libre", 17));
        return row;
    }

    private void RefreshDifficulty()
    {
        foreach (var child in _difficultyRow.GetChildren())
        {
            child.QueueFree();
        }

        var labels = Enum.GetValues<Difficulty>().Select(Say).ToArray();
        var isHost = IsHost;

        var segmented = Paper.Segmented(labels, _difficultyIndex, i =>
        {
            if (!IsHost)
            {
                return;
            }

            _difficultyIndex = i;
            Publish();
        });

        segmented.Modulate = isHost ? Colors.White : Colors.White with { A = 0.55f };
        _difficultyRow.AddChild(segmented);
    }
}
