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
                if (p.Status != Locked)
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
                int kind = AtcKind(s);
                if (kind == 0) _atcApproach++; else if (kind == 3) _atcWaiting++;
            }
            _atcFirst = false;
        }
        // What the ship is doing, for the counts in the head and for its icon:
        // 0 = coming, 1 = docked, 2 = silent, 3 = waiting for a port, 4 = only talks (asks where the port is, wants nothing).
        int AtcKind(AtcShip s)
        {
            if (s.Connected) return 1;
            if (_time - s.Rx >= 5) return 2;
            if (!s.Ask && !s.Way && !s.Fix) return 4;
            return s.Grant && _time - s.Tx < 5 && s.TxOk ? 0 : 3;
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
        const int AtcRows = 9;                     // ships on one page
        void AtcDraw(IMyTextSurface screen)
        {
            RectangleF v; var frame = Open(screen, out v);
            try
            {
                float w = v.Width, h = v.Height, x = v.X, y = v.Y;
                Color dim = new Color(135, 161, 181), line = new Color(30, 65, 85), card = new Color(10, 23, 35);
                // Head: title, the channel, and the three counts as icons (docked, coming, waiting).
                Txt(frame, screen, "KONTROLA DOKOW", x + w * .04f, y + h * .036f, w * .42f, h * .044f, CCyan, AtLeft);
                Txt(frame, screen, "MATKA / " + (DockPort ? DockChannel : "DOK RADIO WYL"), x + w * .04f, y + h * .074f, w * .42f, h * .022f, dim, AtLeft);
                int[] counts = { _atcConnected, _atcApproach, _atcWaiting };
                Color[] colors = { CGreen, CCyan, CYellow };
                float icon = Math.Min(w * .045f, h * .045f);
                for (int i = 0; i < 3; i++)
                {
                    float cx = x + w * (.52f + i * .125f);
                    AtcIcon(frame, i == 0 ? 1 : i == 1 ? 0 : 3, cx, y + h * .05f, icon, colors[i]);
                    Txt(frame, screen, counts[i].ToString(), cx + w * .033f, y + h * .05f, w * .06f, h * .05f, colors[i], AtLeft);
                }
                AtcIcon(frame, 2, x + w * .93f, y + h * .05f, icon * 1.2f, _time - _atcRx < 5 ? CGreen : CGray);
                int pages = Math.Max(1, (_atcShips.Count + AtcRows - 1) / AtcRows), page = (int)(_time / 8) % pages;
                if (_atcShips.Count == 0)
                {
                    AtcIcon(frame, 2, x + w * .5f, y + h * .4f, h * .06f, CGray);
                    Txt(frame, screen, "OCZEKIWANIE NA STATKI", x + w * .5f, y + h * .48f, w * .83f, h * .044f, dim);
                }
                // One ship in two short lines: name and age of its last word, then its state and the port or the reason.
                for (int row = 0; row < AtcRows; row++)
                {
                    int index = page * AtcRows + row; float cy = y + h * (.143f + row * .078f);
                    if (index >= _atcShips.Count) break;
                    var ship = _atcShips[index]; Color c; string state = AtcState(ship, out c);
                    Box(frame, "SquareSimple", x + w * .5f, cy, w * .92f, h * .072f, card);
                    Box(frame, "SquareSimple", x + w * .044f, cy, w * .007f, h * .072f, c);
                    AtcIcon(frame, AtcKind(ship), x + w * .085f, cy, Math.Min(w * .045f, h * .045f), c);
                    Txt(frame, screen, AtcName(ship), x + w * .125f, cy - h * .017f, w * .62f, h * .032f, CWhite, AtLeft);
                    Txt(frame, screen, "RX " + AtcAge(ship.Rx), x + w * .95f, cy - h * .017f, w * .18f, h * .024f, dim, AtRight);
                    float used = Txt(frame, screen, state, x + w * .125f, cy + h * .018f, w * .4f, h * .027f, c, AtLeft);
                    string note = ship.Port == null || ship.Port.Closed ? "PORT: --" : AtcShort(ship.Port.CustomName, 34);
                    if (!ship.Connected && _time - ship.Rx < 5 && !ship.Grant && ship.Reason.Length > 0) note = AtcShort(ship.Reason, 45);
                    Txt(frame, screen, note, x + w * .95f, cy + h * .018f, w * .81f - used, h * .024f, dim, AtRight);
                }
                Box(frame, "SquareSimple", x + w * .5f, y + h * .842f, w * .92f, 1, line);
                Txt(frame, screen, "RX " + _atcReceived + " / " + AtcAge(_atcRx), x + w * .04f, y + h * .872f, w * .27f, h * .028f, _time - _atcRx < 5 ? CGreen : dim, AtLeft);
                Txt(frame, screen, "NIEPOLACZONE " + _atcOpen + " / BLAD " + _atcFailed + (pages > 1 ? " / STR " + (page + 1) + "/" + pages : ""), x + w * .5f, y + h * .872f, w * .36f, h * .024f, dim);
                Txt(frame, screen, "TX " + _atcSent + " / " + AtcAge(_atcTx), x + w * .96f, y + h * .872f, w * .27f, h * .028f, _time - _atcTx < 5 ? CCyan : dim, AtRight);
                for (int i = 0; i < 2; i++)
                {
                    string e = i < _atcEvents.Count ? AtcAge(_atcEventTimes[i]) + " / " + AtcShort(_atcEvents[i], 57) : i == 0 ? "BRAK ZDARZEN W TEJ SESJI" : "";
                    Txt(frame, screen, e, x + w * .04f, y + h * (.917f + i * .04f), w * .92f, h * .028f, i == 0 ? CWhite : dim, AtLeft);
                }
            }
            finally { frame.Dispose(); }
        }
        // Icons: 0 = coming (arrow), 1 = docked (connector), 2 = signal (bars), 3 = waiting (clock), 4 = only talks (dot).
        void AtcIcon(MySpriteDrawFrame f, int kind, float x, float y, float size, Color c)
        {
            if (kind == 4) Box(f, "Circle", x, y, size * .3f, size * .3f, c);
            else if (kind == 3)
            {
                Box(f, "CircleHollow", x, y, size, size, c);
                Box(f, "SquareSimple", x, y - size * .14f, size * .1f, size * .34f, c);
                Box(f, "SquareSimple", x + size * .11f, y, size * .28f, size * .1f, c);
            }
            else if (kind == 2)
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
