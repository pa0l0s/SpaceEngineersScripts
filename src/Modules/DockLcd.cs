using System;
using System.Collections.Generic;
using Sandbox.ModAPI.Ingame;
using VRage.Game.GUI.TextPanel;
using VRageMath;

namespace ScriptingClass
{
    public partial class Program
    {
        /// Copy code from here

        // =====================================================================
        // DockLcd: which ships are docked, coming or waiting, on an LCD panel with [SEAI] DOK in the name.
        // By Zbig281, from https://github.com/Zbig281/SEAI (StartShipPaoloDock, SEAI DOK 1.2), MIT licence.
        // Shows only: it never asks for a port and never gives one. Part of StartShip, uses its ports and its drawing.
        // =====================================================================

        // ------- CONFIG -------
        static readonly bool DockLcd = true;       // the screen of the ports
        const string DockLcdTag = "[SEAI] DOK";    // in the name of the LCD panel, on the grid of this programmable block
        // ----------------------

        class AtcShip
        {
            public long Id;
            public string Name = "", Reason = "";
            public IMyShipConnector Port;
            public double Rx = -1e9, Tx = -1e9;
            public bool Ask, Way, Fix, Grant, Works, Connected, Seen, TxOk = true;
        }
        readonly List<AtcShip> _atcShips = new List<AtcShip>();
        readonly List<IMyTextPanel> _atcPanels = new List<IMyTextPanel>();
        readonly List<string> _atcEvents = new List<string>();
        readonly List<double> _atcEventTimes = new List<double>();
        double _atcDraw = -1e9, _atcFind = -1e9, _atcRx = -1e9, _atcTx = -1e9;
        long _atcReceived, _atcSent, _atcFailed;
        int _atcConnected, _atcApproach, _atcWaiting, _atcOpen;
        bool _atcFirst = true;
        AtcShip AtcGet(long id)
        {
            for (int i = 0; i < _atcShips.Count; i++) if (_atcShips[i].Id == id) return _atcShips[i];
            if (_atcShips.Count >= 24)
            {
                int oldest = -1;
                for (int i = 0; i < _atcShips.Count; i++)
                    if (!_atcShips[i].Connected && (oldest < 0 || _atcShips[i].Rx < _atcShips[oldest].Rx)) oldest = i;
                if (oldest < 0) return null;
                _atcShips.RemoveAt(oldest);
            }
            var ship = new AtcShip { Id = id };
            _atcShips.Add(ship);
            return ship;
        }
        string AtcName(AtcShip s)
        {
            if (s.Name.Length > 0) return AtcShort(s.Name, 19) + " #" + (s.Id % 1000000).ToString("000000");
            string id = s.Id.ToString();
            return "STATEK #" + id.Substring(Math.Max(0, id.Length - 6));
        }
        static string AtcShort(string text, int max)
        {
            text = (text ?? "").Replace('\n', ' ').Replace('\r', ' ').Trim();
            return text.Length <= max ? text : text.Substring(0, max - 2) + "..";
        }
        void AtcEvent(string text)
        {
            if (_atcEvents.Count > 0 && _atcEvents[0] == text && _time - _atcEventTimes[0] < 5) return;
            _atcEvents.Insert(0, text); _atcEventTimes.Insert(0, _time);
            if (_atcEvents.Count > 8) { _atcEvents.RemoveAt(8); _atcEventTimes.RemoveAt(8); }
        }
        void AtcReceive(long id, int flags, bool mine)
        {
            if (!DockLcd || id == 0) return;
            try
            {
                var s = AtcGet(id); if (s == null) return;
                bool newSignal = _time - s.Rx >= 5, ask = mine && (flags & 1) != 0;
                if (ask && !s.Ask) AtcEvent("RX: PROSBA O PORT / " + AtcName(s));
                else if (newSignal) AtcEvent("RX: ZGLOSIL SIE / " + AtcName(s));
                s.Rx = _atcRx = _time; s.Ask = ask; s.Way = mine && (flags & 2) != 0; s.Fix = mine && (flags & 16) != 0;
                _atcReceived++;
            }
            catch (Exception) { }
        }
        void AtcTransmit(long id, bool sent, IMyShipConnector port, bool grant, bool works, string reason)
        {
            if (!DockLcd || id == 0) return;
            try
            {
                var s = AtcGet(id); if (s == null) return;
                s.Port = port; s.Works = works; s.Reason = reason ?? "";
                if (!sent)
                {
                    if (s.TxOk) AtcEvent("TX: BRAK ZASIEGU / " + AtcName(s));
                    s.TxOk = false; s.Grant = false; _atcFailed++; return;
                }
                if (grant && !s.Grant) AtcEvent("TX: ZGODA NA MANEWR / " + AtcName(s));
                else if (s.Tx < -1e8 || _time - s.Tx > 5)
                    AtcEvent(port == null ? "TX: BRAK PORTU / " + AtcName(s) : "TX: POZYCJA PORTU / " + AtcName(s));
                s.TxOk = true; s.Grant = grant && works; s.Tx = _atcTx = _time; _atcSent++;
            }
            catch (Exception) { }
        }
        void AtcSnapshot()
        {
            _atcConnected = _atcApproach = _atcWaiting = _atcOpen = 0;
            for (int i = 0; i < _atcShips.Count; i++) _atcShips[i].Seen = false;
            for (int i = 0; i < _cons.Count; i++)
            {
                var p = _cons[i]; if (p == null || !Ours(p)) continue;
                if (p.Status != MyShipConnectorStatus.Connected)
                {
                    _atcOpen++;
                    continue;
                }
                _atcConnected++;
                var other = p.OtherConnector; if (other == null) continue;
                var s = AtcGet(other.EntityId); if (s == null) continue;
                s.Seen = true; s.Port = p;
                if (other.CubeGrid != null) s.Name = other.CubeGrid.CustomName;
                if (!s.Connected && !_atcFirst) AtcEvent("POLACZONY / " + AtcName(s));
            }
            for (int i = 0; i < _atcShips.Count; i++)
            {
                var s = _atcShips[i];
                if (s.Connected && !s.Seen) AtcEvent("ODLACZONY / " + AtcName(s));
                s.Connected = s.Seen;
                if (s.Connected || _time - s.Rx >= 5) continue;
                if (s.Grant && _time - s.Tx < 5 && s.TxOk && (s.Ask || s.Way || s.Fix)) _atcApproach++;
                else if (s.Ask || s.Way || s.Fix) _atcWaiting++;
            }
            _atcFirst = false;
        }
        string AtcState(AtcShip s, out Color color)
        {
            color = CGray;
            if (s.Connected) { color = CGreen; return "ZADOKOWANY"; }
            if (_time - s.Rx >= 5) return "BRAK SYGNALU";
            color = CYellow;
            if (!s.TxOk) return "TX: BRAK ZASIEGU";
            if (s.Tx < -1e8) return "ODEBRANO ZGLOSZENIE";
            if (s.Port == null || s.Port.Closed) return "BRAK PORTU";
            if (!s.Works) return "PORT NIEDOSTEPNY";
            if (s.Grant && _time - s.Tx < 5)
            {
                color = CCyan;
                if (s.Port.Status == MyShipConnectorStatus.Connectable) return "KONEKTOR GOTOWY";
                if (s.Fix) return "NAPRAWIA STATEK";
                return s.Way ? "MANEWR W KORYTARZU" : "ZGODA NA PODEJSCIE";
            }
            if (s.Ask || s.Way || s.Fix) return "CZEKA NA ZGODE";
            color = CCyan; return "LACZNOSC / POZYCJA";
        }
        string AtcAge(double time)
        {
            if (time < -1e8) return "--";
            double age = Math.Max(0, _time - time);
            return age < 1 ? "TERAZ" : age < 60 ? age.ToString("0") + " s" : (age / 60).ToString("0") + " min";
        }
        void AtcTick()
        {
            if (!DockLcd || _time - _atcDraw < 1) return;
            _atcDraw = _time;
            try
            {
                if (_time - _atcFind >= 10)
                {
                    _atcFind = _time;
                    GridTerminalSystem.GetBlocksOfType(_atcPanels, p => p.CubeGrid == Me.CubeGrid && p.CustomName.IndexOf(DockLcdTag, StringComparison.OrdinalIgnoreCase) >= 0 && !p.CustomName.Contains(IgnoreTag));
                }
                if (_atcPanels.Count == 0) return;
                AtcSnapshot();
                for (int i = 0; i < _atcPanels.Count; i++)
                {
                    var p = _atcPanels[i];
                    if (p.Closed || p.CubeGrid != Me.CubeGrid || !p.IsFunctional || p.CustomName.Contains(IgnoreTag) || p.CustomName.IndexOf(DockLcdTag, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    try
                    {
                        if (!p.Enabled) continue;          // power saving with nobody aboard, or switched off by hand
                        IMyTextSurface screen = p;
                        screen.ContentType = ContentType.SCRIPT; screen.Script = ""; screen.ScriptBackgroundColor = new Color(3, 8, 14);
                        AtcDraw(screen);
                    }
                    catch (Exception) { Echo("LCD DOK: nie mozna rysowac " + p.CustomName); }
                }
            }
            catch (Exception) { Echo("LCD DOK: blad odczytu panelu"); }
        }
        // Rendering uses only the display snapshot. It never requests or grants a port.
        void AtcDraw(IMyTextSurface screen)
        {
            RectangleF v; var frame = Open(screen, out v);
            try
            {
                float w = v.Width, h = v.Height, x = v.X, y = v.Y;
                Color dim = new Color(135, 161, 181), line = new Color(30, 65, 85), card = new Color(10, 23, 35);
                Txt(frame, screen, "KONTROLA DOKOW", x + w * .04f, y + h * .055f, w * .76f, h * .055f, CCyan, TextAlignment.LEFT);
                AtcIcon(frame, 2, x + w * .92f, y + h * .055f, Math.Min(w * .065f, h * .06f), _time - _atcRx < 5 ? CGreen : CGray);
                Txt(frame, screen, "MATKA / " + (DockPort ? DockChannel : "DOK RADIO WYL"), x + w * .04f, y + h * .105f, w * .9f, h * .027f, dim, TextAlignment.LEFT);
                string[] labels = { "POLACZONE", "PODEJSCIE", "CZEKAJA" };
                int[] counts = { _atcConnected, _atcApproach, _atcWaiting };
                Color[] colors = { CGreen, CCyan, CYellow };
                for (int i = 0; i < 3; i++)
                {
                    float cx = x + w * (.19f + i * .31f);
                    Box(frame, "SquareSimple", cx, y + h * .205f, w * .285f, h * .14f, card);
                    AtcIcon(frame, i == 0 ? 1 : 0, cx - w * .077f, y + h * .185f, Math.Min(w * .047f, h * .055f), colors[i]);
                    Txt(frame, screen, counts[i].ToString(), cx + w * .015f, y + h * .185f, w * .13f, h * .071f, colors[i], TextAlignment.CENTER);
                    Txt(frame, screen, labels[i], cx, y + h * .245f, w * .26f, h * .027f, dim, TextAlignment.CENTER);
                }
                int pages = Math.Max(1, (_atcShips.Count + 2) / 3), page = (int)(_time / 8) % pages;
                Txt(frame, screen, "STATKI / " + (page + 1) + "/" + pages, x + w * .04f, y + h * .307f, w * .53f, h * .028f, dim, TextAlignment.LEFT);
                Txt(frame, screen, "NIEPOLACZONE: " + _atcOpen, x + w * .96f, y + h * .307f, w * .4f, h * .025f, dim, TextAlignment.RIGHT);
                for (int row = 0; row < 3; row++)
                {
                    int index = page * 3 + row; float cy = y + h * (.39f + row * .123f);
                    if (index >= _atcShips.Count)
                    {
                        if (_atcShips.Count == 0 && row == 1)
                        {
                            AtcIcon(frame, 2, x + w * .5f, cy - h * .04f, h * .05f, CGray);
                            Txt(frame, screen, "OCZEKIWANIE NA STATKI", x + w * .5f, cy + h * .02f, w * .83f, h * .044f, dim, TextAlignment.CENTER);
                        }
                        continue;
                    }
                    var ship = _atcShips[index]; Color c; string state = AtcState(ship, out c);
                    Box(frame, "SquareSimple", x + w * .5f, cy, w * .92f, h * .11f, card);
                    Box(frame, "SquareSimple", x + w * .044f, cy, w * .007f, h * .11f, c);
                    AtcIcon(frame, ship.Connected ? 1 : 0, x + w * .09f, cy - h * .006f, Math.Min(w * .055f, h * .05f), c);
                    Txt(frame, screen, AtcName(ship), x + w * .145f, cy - h * .029f, w * .53f, h * .033f, CWhite, TextAlignment.LEFT);
                    Txt(frame, screen, "RX " + AtcAge(ship.Rx), x + w * .935f, cy - h * .029f, w * .24f, h * .025f, dim, TextAlignment.RIGHT);
                    Txt(frame, screen, state, x + w * .145f, cy + h * .003f, w * .77f, h * .032f, c, TextAlignment.LEFT);
                    string note = ship.Port == null || ship.Port.Closed ? "PORT: --" : AtcShort(ship.Port.CustomName, 34);
                    if (!ship.Connected && _time - ship.Rx < 5 && !ship.Grant && ship.Reason.Length > 0) note = AtcShort(ship.Reason, 45);
                    Txt(frame, screen, note, x + w * .145f, cy + h * .035f, w * .77f, h * .025f, dim, TextAlignment.LEFT);
                }
                Box(frame, "SquareSimple", x + w * .5f, y + h * .704f, w * .92f, 1, line);
                Txt(frame, screen, "RX " + _atcReceived + " / " + AtcAge(_atcRx), x + w * .04f, y + h * .737f, w * .43f, h * .032f, _time - _atcRx < 5 ? CGreen : dim, TextAlignment.LEFT);
                Txt(frame, screen, "TX " + _atcSent + " / " + AtcAge(_atcTx), x + w * .96f, y + h * .737f, w * .43f, h * .032f, _time - _atcTx < 5 ? CCyan : dim, TextAlignment.RIGHT);
                Txt(frame, screen, "RX: ZGLOSZENIA   TX: ODPOWIEDZI / BLAD " + _atcFailed, x + w * .5f, y + h * .778f, w * .91f, h * .023f, dim, TextAlignment.CENTER);
                for (int i = 0; i < 2; i++)
                {
                    string e = i < _atcEvents.Count ? AtcAge(_atcEventTimes[i]) + " / " + AtcShort(_atcEvents[i], 57) : i == 0 ? "BRAK ZDARZEN W TEJ SESJI" : "";
                    Txt(frame, screen, e, x + w * .04f, y + h * (.834f + i * .051f), w * .92f, h * .031f, i == 0 ? CWhite : dim, TextAlignment.LEFT);
                }
                Txt(frame, screen, "TX = NADANO / POLACZENIE = KONEKTOR", x + w * .5f, y + h * .954f, w * .92f, h * .024f, dim, TextAlignment.CENTER);
            }
            finally { frame.Dispose(); }
        }
        void AtcIcon(MySpriteDrawFrame f, int kind, float x, float y, float size, Color c)
        {
            if (kind == 2)
            {
                for (int i = 0; i < 3; i++) Box(f, "SquareSimple", x + size * (i - 1) * .32f, y + size * (.25f - i * .13f), size * .21f, size * (.3f + i * .26f), c);
            }
            else if (kind == 1)
            {
                Box(f, "SquareSimple", x - size * .32f, y, size * .18f, size * .8f, c);
                Box(f, "SquareSimple", x + size * .32f, y, size * .18f, size * .8f, c);
                Box(f, "SquareSimple", x, y, size * .75f, size * .24f, c);
            }
            else
            {
                Box(f, "Triangle", x, y - size * .16f, size * .6f, size * .64f, c);
                Box(f, "SquareSimple", x, y + size * .25f, size * .27f, size * .42f, c);
                Box(f, "SquareSimple", x, y + size * .21f, size, size * .16f, c);
            }
        }

        //Copy to here
    }
}
