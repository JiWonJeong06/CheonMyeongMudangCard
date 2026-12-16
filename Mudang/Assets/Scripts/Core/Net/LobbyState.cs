using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Mudang.Core.Net
{
    /// <summary>
    /// 대기실 · 캐릭터 선택 규칙 (혼자 하기 · 멀티 같이 씀). 멀티에서는 방장만 이 상태를 바꾸고,
    /// 손님은 「이 자리 맡기 / 이 캐릭터로」 요청만 보낸다 → 방장이 여기서 확인한 뒤 결과를 모두에게 보냄.
    ///
    /// 확정 규칙 (결정 기록 D):
    /// - 진형 = 캐릭터 선택 자리 1 · 2 · 3 (앞 · 가운데 · 뒤), 한 판 동안 고정
    /// - 2인: 각자 파티 자리를 고름 (최소 1명씩). 3인: 한 사람이 한 자리
    /// - 파티는 항상 3명, 같은 캐릭터 둘은 안 됨
    /// </summary>
    public sealed class LobbyState
    {
        public const int Slots = 3;
        public const int NoPlayer = -1;

        /// <summary>자리마다 맡은 사람(플레이어 번호, 없으면 -1)과 캐릭터(없으면 null).</summary>
        public readonly int[] Owner = { NoPlayer, NoPlayer, NoPlayer };
        public readonly string[] Character = new string[Slots];

        /// <summary>방에 있는 사람 (0 = 방장). 혼자 하기면 [0].</summary>
        public readonly List<int> Players = new List<int> { 0 };

        /// <summary>사람별 닉네임 (없으면 화면에서 「방장 · 손님 N」).</summary>
        public readonly Dictionary<int, string> Names = new Dictionary<int, string>();

        public const int MaxNameLength = 10;

        /// <summary>닉네임 다듬기: 주고받기 기호(; , | =)와 글자 꾸밈(&lt; &gt;) · 제어 문자를 빼고, 앞뒤 빈칸 없이 10자까지. 비면 null.</summary>
        public static string CleanName(string name)
        {
            if (name == null) return null;
            var sb = new StringBuilder();
            foreach (var ch in name)
                if (!char.IsControl(ch) && !char.IsSurrogate(ch) && ";,|=<>\\".IndexOf(ch) < 0) sb.Append(ch);
            var s = sb.ToString().Trim();
            if (s.Length > MaxNameLength) s = s.Substring(0, MaxNameLength).Trim();
            return s.Length == 0 ? null : s;
        }

        /// <summary>닉네임 정하기 (방에 있는 사람만). 비우면 지움.</summary>
        public void SetName(int player, string name)
        {
            if (!Players.Contains(player)) return;
            var n = CleanName(name);
            if (n == null) Names.Remove(player); else Names[player] = n;
        }

        public string NameOf(int player) => Names.TryGetValue(player, out var n) ? n : null;

        /// <summary>저장한 판 이어 하기: 캐릭터는 저장대로 고정, 자리만 고름.</summary>
        public bool Locked { get; private set; }

        readonly IReadOnlyCollection<string> validCharacters;

        /// <summary>저장한 판의 캐릭터로 고정 (방장). null이면 고정 풂.</summary>
        public string Lock(IList<string> characters)
        {
            if (characters == null) { Locked = false; for (int i = 0; i < Slots; i++) Character[i] = null; return null; }
            if (characters.Count != Slots || characters.Any(c => c == null || !validCharacters.Contains(c)) || characters.Distinct().Count() != Slots)
                return L.T("저장한 판의 파티가 이상해요");
            for (int i = 0; i < Slots; i++) Character[i] = characters[i];
            Locked = true;
            return null;
        }

        public LobbyState(IReadOnlyCollection<string> validCharacters)
        {
            this.validCharacters = validCharacters;
        }

        public int SlotsOf(int player) => Owner.Count(o => o == player);

        public void AddPlayer(int player)
        {
            if (!Players.Contains(player)) Players.Add(player);
        }

        /// <summary>사람이 나가면 그 사람 자리는 비고 캐릭터도 빠짐.</summary>
        public void RemovePlayer(int player)
        {
            Players.Remove(player);
            Names.Remove(player);
            for (int i = 0; i < Slots; i++)
                if (Owner[i] == player) { Owner[i] = NoPlayer; if (!Locked) Character[i] = null; }
        }

        /// <summary>빈 자리 맡기. 다른 사람이 자리를 고를 수 있도록, 한 사람이 가질 수 있는 자리 수를 제한한다.</summary>
        public string Take(int player, int slot)
        {
            if (!Players.Contains(player)) return L.T("방에 없는 사람");
            if (slot < 0 || slot >= Slots) return L.T("없는 자리");
            if (Owner[slot] == player) return null;
            if (Owner[slot] != NoPlayer) return L.T("다른 사람이 맡은 자리예요");
            if (SlotsOf(player) >= MaxSlotsPerPlayer) return L.F("지금 인원에서는 한 사람이 {0}자리까지 맡을 수 있어요", MaxSlotsPerPlayer);
            Owner[slot] = player;
            return null;
        }

        /// <summary>내 자리 비우기.</summary>
        public string Release(int player, int slot)
        {
            if (slot < 0 || slot >= Slots) return L.T("없는 자리");
            if (Owner[slot] != player) return L.T("내 자리가 아니에요");
            Owner[slot] = NoPlayer;
            if (!Locked) Character[slot] = null;
            return null;
        }

        /// <summary>
        /// 내 자리에 캐릭터 놓기 (2026-12-13 정지원). 그 캐릭터가 내 다른 자리에 있으면 옮겨 오고,
        /// 이 자리에 있던 캐릭터는 그 자리로 보냄 (서로 바꾸기, 이 자리가 비었으면 그냥 옮김).
        /// 다른 사람 자리에 있는 캐릭터는 그 사람 동의 없이 못 가져옴.
        /// </summary>
        public string Pick(int player, int slot, string characterId)
        {
            if (slot < 0 || slot >= Slots) return L.T("없는 자리");
            if (Owner[slot] != player) return L.T("내 자리가 아니에요");
            if (Locked) return L.T("저장한 판을 이어 해서 캐릭터는 바꿀 수 없어요");
            if (characterId == null || !validCharacters.Contains(characterId)) return L.T("없는 캐릭터");
            for (int i = 0; i < Slots; i++)
                if (i != slot && Character[i] == characterId)
                {
                    if (Owner[i] != player) return L.T("다른 사람 자리에 있는 캐릭터예요");
                    Character[i] = Character[slot]; // 서로 바꾸기 (비었으면 그 자리는 빔)
                    break;
                }
            Character[slot] = characterId;
            return null;
        }

        /// <summary>1명 = 3자리, 2명 = 2자리(그래야 상대가 1자리 이상), 3명 = 1자리.</summary>
        public int MaxSlotsPerPlayer => Slots - (Math.Min(Players.Count, Slots) - 1);

        /// <summary>자리 이름 (2026-12-14 정지원: 전방 · 중앙 · 후방). 화면 글 lobby.01~03과 같게.</summary>
        static readonly string[] SlotNames = { "전방", "중앙", "후방" };

        /// <summary>시작할 수 있으면 null, 아니면 이유.</summary>
        public string CanStart()
        {
            if (Players.Count > Slots) return L.T("사람이 너무 많아요");
            for (int i = 0; i < Slots; i++)
            {
                if (Owner[i] == NoPlayer) return $"{SlotNames[i]}을 맡은 사람이 없어요";
                if (Character[i] == null) return $"{SlotNames[i]}의 캐릭터를 골라 주세요";
            }
            foreach (var p in Players)
                if (SlotsOf(p) == 0) return L.T("모든 사람이 자리를 하나 이상 맡아야 해요");
            return null;
        }

        /// <summary>자리 1 · 2 · 3 순서의 캐릭터 = 진형.</summary>
        public List<string> PartyInSlotOrder() => Character.ToList();

        // ---------- 주고받기 (방장 → 모두) ----------
        // 모양: 「사람,사람,..;주인,주인,주인;캐릭터,캐릭터,캐릭터;L;사람=닉네임|사람=닉네임」 (빈 캐릭터는 -)

        public string Encode()
        {
            var sb = new StringBuilder();
            sb.Append(string.Join(",", Players)).Append(';');
            sb.Append(string.Join(",", Owner)).Append(';');
            sb.Append(string.Join(",", Character.Select(c => c ?? "-")));
            sb.Append(';').Append(Locked ? "L" : "");
            sb.Append(';').Append(string.Join("|", Players.Where(Names.ContainsKey).Select(p => p + "=" + Names[p])));
            return sb.ToString();
        }

        /// <summary>받은 글로 상태를 덮어씀. 모양이 이상하면 false (아무것도 안 바꿈).</summary>
        public bool TryDecode(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > 400) return false;
            var parts = text.Split(';');
            if ((parts.Length != 4 && parts.Length != 5) || (parts[3] != "" && parts[3] != "L")) return false;
            var players = new List<int>();
            foreach (var s in parts[0].Split(','))
            {
                if (!int.TryParse(s, out int p) || p < 0 || p > 1000) return false;
                players.Add(p);
            }
            var owners = parts[1].Split(',');
            var chars = parts[2].Split(',');
            if (owners.Length != Slots || chars.Length != Slots || players.Count == 0 || players.Count > 8) return false;
            var o = new int[Slots];
            for (int i = 0; i < Slots; i++)
            {
                if (!int.TryParse(owners[i], out o[i]) || (o[i] != NoPlayer && !players.Contains(o[i]))) return false;
                if (chars[i] != "-" && !validCharacters.Contains(chars[i])) return false;
            }
            var names = new Dictionary<int, string>();
            if (parts.Length == 5 && parts[4] != "")
                foreach (var pair in parts[4].Split('|'))
                {
                    int eq = pair.IndexOf('=');
                    if (eq <= 0 || !int.TryParse(pair.Substring(0, eq), out int np) || !players.Contains(np)) return false;
                    var n = CleanName(pair.Substring(eq + 1));
                    if (n != null) names[np] = n;
                }
            Players.Clear();
            Players.AddRange(players);
            Names.Clear();
            foreach (var kv in names) Names[kv.Key] = kv.Value;
            Locked = parts[3] == "L";
            for (int i = 0; i < Slots; i++)
            {
                Owner[i] = o[i];
                Character[i] = chars[i] == "-" ? null : chars[i];
            }
            return true;
        }
    }
}
