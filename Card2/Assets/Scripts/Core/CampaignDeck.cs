using System.Collections.Generic;

namespace OneJourney.Core
{
    /// <summary>
    /// 战役牌组（A2-16）：存储玩家在战斗外的卡牌集合。
    /// 战斗开始时 CombatManager 从此复制独立副本，战斗结束后仅持久化变更。
    /// </summary>
    public class CampaignDeck
    {
        public readonly List<string> Cards = new List<string>();
        public int Count => Cards.Count;
        private readonly List<string> _active = new List<string>();
        public IReadOnlyList<string> Active => _active;
        public int ReserveCount => Count - _active.Count;

        public static string ValidateActive(List<string> owned, IReadOnlyList<string> active)
        {
            var rules = JourneyRules.Current;
            if (active == null || active.Count < GameStartParameters.MinDeckSize || active.Count > rules.ActiveLimit)
                return $"出战需 {GameStartParameters.MinDeckSize} 至 {rules.ActiveLimit} 张";
            if (owned.Count - active.Count > rules.ReserveLimit)
                return $"备用最多 {rules.ReserveLimit} 张";
            var remaining = new List<string>(owned);
            foreach (var id in active)
                if (!remaining.Remove(id)) return "出战卡牌超过持有数量";
            return null;
        }

        internal void SetActive(IReadOnlyList<string> ids)
        {
            var copy = new List<string>(ids);
            _active.Clear();
            _active.AddRange(copy);
        }

        public string AddBlockReason(string cardId)
        {
            if (Count >= GameStartParameters.MaxDeckSize) return "牌组已满";
            if (string.IsNullOrEmpty(cardId) || !CardCatalog.Exists(cardId)) return "未知卡牌";
            int initial = System.Array.FindAll(GameStartParameters.StartingDeck, id => id == cardId).Length;
            int limit = System.Math.Max(initial, JourneyRules.Current.CopyLimit);
            return Cards.FindAll(id => id == cardId).Count >= limit ? $"同名卡已达 {limit} 张上限" : null;
        }


        /// <summary>已升级的卡牌 ID（事件 E07 / 建筑 B03 使用；同一张卡只能升级一次）。</summary>
        public readonly HashSet<string> UpgradedCards = new HashSet<string>();

        public CampaignDeck(IEnumerable<string> initialCards)
        {
            Cards.AddRange(initialCards);
            // 老存档按原获得顺序分配，保留全部历史副本。
            _active.AddRange(Cards.GetRange(0, System.Math.Min(Count, JourneyRules.Current.ActiveLimit)));
        }

        /// <summary>添加一张卡（不超上限）。返回是否成功。</summary>
        public bool AddCard(string cardId)
        {
            if (AddBlockReason(cardId) != null) return false;
            if (_active.Count < JourneyRules.Current.ActiveLimit) _active.Add(cardId);
            Cards.Add(cardId);
            return true;
        }

        /// <summary>移除一张卡（不低于下限，仅移除第一张匹配的）。返回是否成功。</summary>
        public bool RemoveCard(string cardId)
        {
            if (Cards.Count <= GameStartParameters.MinDeckSize) return false;
            return RemoveCardAt(Cards.IndexOf(cardId)) != null;
        }

        /// <summary>移除指定索引的卡。返回被移除的卡 ID，失败返回 null。</summary>
        public string RemoveCardAt(int index)
        {
            if (Cards.Count <= GameStartParameters.MinDeckSize) return null;
            if (index < 0 || index >= Cards.Count) return null;
            string id = Cards[index];
            // 同名优先删备用。只剩最低出战张数时按获得顺序补位。
            if (Cards.FindAll(c => c == id).Count == _active.FindAll(c => c == id).Count)
            {
                _active.Remove(id);
                if (_active.Count < GameStartParameters.MinDeckSize)
                {
                    var reserve = new List<string>(Cards);
                    foreach (var c in _active) reserve.Remove(c);
                    reserve.Remove(id);
                    _active.Add(reserve[0]);
                }
            }
            Cards.RemoveAt(index);
            if (!Cards.Contains(id)) UpgradedCards.Remove(id);
            return id;
        }

        /// <summary>是否为初始牌组锁定卡（不可被事件移除）。</summary>
        public static bool IsInitialLockedCard(string cardId)
        {
            foreach (var id in GameStartParameters.StartingDeck)
            {
                if (id == cardId) return true;
            }

            return false;
        }

        /// <summary>牌组中是否存在可移除的非初始锁定卡（事件「移除卡」选项的启用条件）。</summary>
        public bool HasRemoveableCard()
        {
            if (Count <= GameStartParameters.MinDeckSize) return false;
            foreach (var id in Cards)
            {
                if (!IsInitialLockedCard(id)) return true; // 仅限事件，营地可删除初始卡
            }

            return false;
        }

        /// <summary>牌组中所有可移除的非初始锁定卡（去重，供界面选择）。</summary>
        public List<string> RemoveableCards()
        {
            var result = new List<string>();
            foreach (var id in Cards)
            {
                if (IsInitialLockedCard(id)) continue;
                if (!result.Contains(id)) result.Add(id);
            }

            return result;
        }

        /// <summary>标记一张卡已升级（同一张卡只能升级一次）。返回是否成功。</summary>
        public bool UpgradeCard(string cardId)
        {
            if (!Cards.Contains(cardId)) return false;
            if (!UpgradedCards.Add(cardId)) return false;
            return true;
        }

        /// <summary>创建深拷贝，供战斗初始化使用。</summary>
        public List<string> CloneCardList()
        {
            return new List<string>(_active);
        }

        public CampaignDeck Clone()
        {
            var clone = new CampaignDeck(Cards);
            clone.SetActive(_active);
            foreach (var id in UpgradedCards) clone.UpgradedCards.Add(id);
            return clone;
        }
    }
}
