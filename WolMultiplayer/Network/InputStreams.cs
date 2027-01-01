using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Input over a line that loses packets. Every message has the newest input, which replaces the older
    /// ones, and all presses and releases that the receiver has not confirmed yet. So a lost message costs
    /// one send interval, no press is lost, doubled or out of order, and nothing waits for anything.
    /// Messages in the other direction carry the confirmations.
    ///
    /// The host passes a guest's input on to the other guests under the player's own numbers (StunnedInput
    /// and OwnPresses count with them). They go on when a new connection or another person takes over the slot (Before): so many things are kept by the number of
    /// a press that a number given twice would make one of them another's. `life` tells the receivers that nothing of before is still to come.
    ///
    /// Not thread safe: NetManager calls it under its input lock.
    /// </summary>
    internal sealed class InputStreams
    {
        // Wire: InputState (InputState.WireSize bytes), [u8 life]
        //       [u8 n] n * [u8 slot][u8 life][u16 newest input that has arrived]
        //       [u8 n] n * [u16 seq][f32 move x,y][f32 aim x,y][u8 pressed][u8 loadout][u8 released][u8 beside][u8 casts][u8 pulls][u8 faces][u16 blow], oldest first
        internal const int Slots = 4;
        // About two seconds of hammering buttons while nothing at all is confirmed. Then the oldest goes;
        // a button that seems to be held because of that is let go (see Take).
        internal const int MostEdges = 32;

        /// <summary>A frame in which buttons were pressed or released.</summary>
        internal struct Edge
        {
            public ushort Seq, Pressed, Released;
            public Vector2 Move, Aim;
            public byte Casts, Beside, Pulls, Loadout, Faces; // see InputState
            public ushort Blow;
        }

        // What one receiver has not confirmed of one player's input.
        private sealed class Outbox
        {
            public byte Life;
            public readonly List<Edge> Edges = new List<Edge>();
        }

        // What has arrived of one player's input.
        private sealed class Inbox
        {
            public bool Any;
            public byte Life;
            public ushort Newest;
            public ushort Down; // buttons as the presses and releases left them
        }

        // Host: the press of an arcana that each player holds right now, see Holds.
        private readonly Edge?[] _holds = new Edge?[Slots];
        private readonly Outbox[,] _out = new Outbox[Slots, Slots]; // [receiver, player]; the host is 0
        private readonly Inbox[] _in = new Inbox[Slots];            // [player]
        // Up to 180 messages a second in each direction: nothing is made anew for them but the message itself.
        private readonly WireReader _reader = new WireReader();
        private readonly WireWriter _writer = new WireWriter();
        private readonly InputState _input = new InputState();
        private readonly List<Edge> _news = new List<Edge>();

        /// <summary>For the log: messages that never came, and presses or releases that a later one brought.</summary>
        internal int Lost, Recovered, Dropped;

        internal InputStreams()
        {
            for (int i = 0; i < Slots; i++)
            {
                _in[i] = new Inbox();
                for (int k = 0; k < Slots; k++) _out[i, k] = new Outbox();
            }
        }

        // Further than anything looks back that tells a new beginning from a delay (StunnedInput.Known, SpentMeter.FarApart).
        internal const int Apart = 1000;
        private readonly ushort[] _before = new ushort[Slots];

        /// <summary>Host: the number before the first input of the connection that has this slot, told with the Welcome. 0: nobody has had it before.</summary>
        internal ushort Before(int slot) => _before[slot];

        /// <summary>Host: the newest number that this slot has had.</summary>
        internal ushort Newest(int slot) => _in[slot].Any ? _in[slot].Newest : _before[slot];

        /// <summary>Host: a new connection has this slot. It knows nothing yet, and counts from where the one before it was.</summary>
        internal void Joined(int slot)
        {
            // One that never said anything has used no number.
            if (_in[slot].Any) _before[slot] = Numbers.After(unchecked((ushort)(_in[slot].Newest + Apart)));
            _in[slot] = new Inbox();
            for (int player = 0; player < Slots; player++) _out[slot, player].Edges.Clear();
            Restart(slot);
            for (int player = 0; player < Slots; player++)
                if (player != slot && _holds[player] is Edge press) Add(_out[slot, player], press);
        }

        /// <summary>
        /// Host, over and over: the press of an arcana whose button this player still holds, null = none. Whoever joins now gets it as the first press of that player: it was
        /// confirmed by all others long ago, and without it the cast would have no name there (CopiedCast.MissedHeld).
        /// </summary>
        internal void Holds(int player, Edge? press) => _holds[player] = press;

        /// <summary>Host: the numbers of this player start anew for everybody.</summary>
        internal void Restart(int player)
        {
            _holds[player] = null;
            for (int to = 0; to < Slots; to++)
            {
                _out[to, player].Life++;
                _out[to, player].Edges.Clear();
            }
        }

        /// <summary>The next message for this receiver. Call it once for every input, in order.</summary>
        internal byte[] Pack(int to, InputState input, bool forPuppets)
        {
            ushort allowed = forPuppets ? InputState.PuppetButtons : (ushort)0xFFFF;
            var box = _out[to, input.Slot];
            var edge = new Edge
            {
                Seq = input.Seq, Move = input.MoveVector, Aim = input.AimVector,
                Pressed = (ushort)(InputState.MaskOf(input.PressedButtons) & allowed),
                Released = (ushort)(InputState.MaskOf(input.ReleasedButtons) & allowed),
                Casts = input.Casts, Beside = input.Beside, Pulls = input.Pulls, Loadout = input.Loadout, Faces = input.Faces, Blow = input.Blow
            };
            if ((edge.Pressed | edge.Released) != 0) Add(box, edge);
            return Write(to, input, allowed, box);
        }

        /// <summary>Host: passes on what Take returned. blow: see InputState.Blow. mayUse: this wizard's signature is ready here too.</summary>
        internal byte[] Forward(int to, InputState input, List<Edge> news, ushort blow = 0, bool mayUse = false)
        {
            var box = _out[to, input.Slot];
            foreach (var one in news)
            {
                var edge = one;
                edge.Pressed &= InputState.PuppetButtons;
                edge.Released &= InputState.PuppetButtons;
                edge.Blow = blow;
                if (!mayUse)
                {
                    edge.Casts = InputState.WithoutSignature(edge.Released, edge.Casts);
                    edge.Beside = InputState.WithoutSignature(0, edge.Beside);
                }
                if ((edge.Pressed | edge.Released) != 0) Add(box, edge);
            }
            return Write(to, input, InputState.PuppetButtons, box);
        }

        private void Add(Outbox box, Edge edge)
        {
            if (box.Edges.Count >= MostEdges)
            {
                box.Edges.RemoveAt(0);
                Dropped++;
            }
            box.Edges.Add(edge);
        }

        private byte[] Write(int to, InputState input, ushort allowed, Outbox box)
        {
            var w = _writer.Begin();
            input.Write(w, allowed);
            w.Write(box.Life);
            // The host confirms to a guest its own input, a guest confirms to the host all others'.
            int first = to, last = to != 0 ? to : Slots - 1;
            byte count = 0;
            for (int i = first; i <= last; i++) if (_in[i].Any) count++;
            w.Write(count);
            for (int i = first; i <= last; i++)
            {
                if (!_in[i].Any) continue;
                w.Write((byte)i);
                w.Write(_in[i].Life);
                w.Write(_in[i].Newest);
            }
            w.Write((byte)box.Edges.Count);
            foreach (var edge in box.Edges)
            {
                w.Write(edge.Seq);
                InputState.WriteDirection(w, edge.Move);
                InputState.WriteDirection(w, edge.Aim);
                w.Write((byte)edge.Pressed);
                w.Write(edge.Loadout);
                w.Write((byte)edge.Released);
                w.Write(edge.Beside);
                w.Write(edge.Casts);
                w.Write(edge.Pulls);
                w.Write(edge.Faces);
                w.Write(edge.Blow);
            }
            return _writer.Message();
        }

        /// <summary>
        /// A message from this sender (0 = the host). Returns the presses and releases that are new, oldest
        /// first, or null when a newer message was here already: then there is nothing new in this one.
        /// What it returns, and input with its sets, is only good until the next call.
        /// </summary>
        internal List<Edge>? Take(byte[] data, int from, out InputState input)
        {
            var news = _news;
            news.Clear();
            var r = _reader.Over(data);
            input = _input;
            input.ReadFrom(r);
            if (input.Slot >= Slots) throw new InvalidDataException($"InputState for slot {input.Slot}");
            byte life = r.ReadByte();
            var box = _in[input.Slot];
            // A guest's own numbers start anew only with a new connection (Joined).
            bool anew = !box.Any || (from == 0 && life != box.Life);
            bool old = box.Any && (anew ? (sbyte)(life - box.Life) < 0 : (short)(input.Seq - box.Newest) <= 0);

            int count = r.ReadByte();
            if (count > Slots) throw new InvalidDataException($"{count} confirmations");
            for (int i = 0; i < count; i++)
            {
                byte player = r.ReadByte(), itsLife = r.ReadByte();
                ushort arrived = r.ReadUInt16();
                if (player < Slots) Confirm(_out[from, player], itsLife, arrived);
            }

            count = r.ReadByte();
            if (count > MostEdges) throw new InvalidDataException($"{count} presses");
            for (int i = 0; i < count; i++)
            {
                var edge = new Edge
                {
                    Seq = r.ReadUInt16(), Move = InputState.ReadDirection(r), Aim = InputState.ReadDirection(r),
                    Pressed = r.ReadByte(), Loadout = r.ReadByte(), Released = r.ReadByte(), Beside = r.ReadByte(), Casts = r.ReadByte(), Pulls = r.ReadByte(), Faces = r.ReadByte(), Blow = r.ReadUInt16()
                };
                if ((short)(input.Seq - edge.Seq) < 0
                    || (news.Count > 0 && (short)(edge.Seq - news[news.Count - 1].Seq) <= 0))
                    throw new InvalidDataException("presses out of order");
                if (anew || (short)(edge.Seq - box.Newest) > 0) news.Add(edge);
            }
            if (!_reader.AtEnd) throw new InvalidDataException($"InputState of {data.Length} bytes");
            _reader.Done();
            if (old) return null;

            // Whole and new: only now does it count.
            ushort down = box.Down, pressedNow = 0; // pressedNow: and not let go in the same frame
            foreach (var edge in news)
            {
                down = (ushort)((down | edge.Pressed) & ~edge.Released);
                if (edge.Seq == input.Seq) pressedNow = (ushort)(edge.Pressed & ~edge.Released);
                else Recovered++;
            }
            if (!anew) Lost += (ushort)(input.Seq - box.Newest) - 1;
            ushort held = InputState.MaskOf(input.HeldButtons);
            // Its release never came: the player opened a menu, or it was dropped (MostEdges). Only for
            // arcana, which would go on for ever; the game's menus act on a release of Interact or Confirm.
            ushort stuck = (ushort)(down & ~held & ~pressedNow & InputState.PuppetButtons);
            if (stuck != 0) LetGo(news, input, stuck);
            box.Any = true;
            box.Life = life;
            box.Newest = input.Seq;
            box.Down = (ushort)(held | pressedNow);
            return news;
        }

        private static void LetGo(List<Edge> news, InputState input, ushort buttons)
        {
            int last = news.Count - 1;
            if (last >= 0 && news[last].Seq == input.Seq)
            {
                var edge = news[last];
                edge.Released |= buttons;
                news[last] = edge;
            }
            else news.Add(new Edge { Seq = input.Seq, Move = input.MoveVector, Aim = input.AimVector, Released = buttons });
        }

        private static void Confirm(Outbox box, byte life, ushort arrived)
        {
            if (life != box.Life) return;
            // Every message had all unconfirmed ones, so whoever has this one has all before it.
            while (box.Edges.Count > 0 && (short)(arrived - box.Edges[0].Seq) >= 0) box.Edges.RemoveAt(0);
        }
    }
}
