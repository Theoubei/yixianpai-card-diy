using System.Collections.Generic;
using System.Globalization;

namespace CardDiy.Core
{
    /// <summary>
    /// DIY 卡库管理（纯 Core）：维护当前编辑中的卡牌列表、选中项与导入导出。
    /// </summary>
    public sealed class DiyCardLibrary
    {
        public const int MaxPersistedChars = 180000;

        readonly List<DiyCard> _cards = new List<DiyCard>();
        int _selectedIndex = -1;
        int _nextIdSeq = 1;

        public int Count { get { return _cards.Count; } }
        public int SelectedIndex { get { return _selectedIndex; } }

        public DiyCard SelectedCard
        {
            get
            {
                if (_selectedIndex < 0 || _selectedIndex >= _cards.Count) return null;
                return _cards[_selectedIndex];
            }
        }

        public DiyCard GetAt(int index)
        {
            if (index < 0 || index >= _cards.Count) return null;
            return _cards[index];
        }

        public void EnsureDefaultCards()
        {
            if (_cards.Count > 0) return;

            var c1 = new DiyCard();
            c1.Id = NextId();
            c1.Name = "青莲剑诀";
            c1.Realm = DiyRealm.HuaShen;
            c1.StarLevel = 1;
            c1.Sect = DiySect.YunLingJianZong;
            c1.Career = DiyCareer.None;
            c1.CardType = DiyCardType.Normal;
            c1.AnimaCost = 1;
            c1.ArtCardId = 1000001;
            c1.DescLv1 = "8攻\n获得2点剑意";
            c1.DescLv2 = "11攻\n获得3点剑意";
            c1.DescLv3 = "14攻\n获得4点剑意";
            c1.Author = "示例";
            _cards.Add(c1);

            var c2 = new DiyCard();
            c2.Id = NextId();
            c2.Name = "星轨推演";
            c2.Realm = DiyRealm.YuanYing;
            c2.StarLevel = 1;
            c2.Sect = DiySect.QiXingGe;
            c2.Career = DiyCareer.None;
            c2.CardType = DiyCardType.Normal;
            c2.AnimaCost = 0;
            c2.ActionAgain = true;
            c2.ArtCardId = 2000001;
            c2.DescLv1 = "获得2层[卦象]与1点灵气\n[再次行动]";
            c2.DescLv2 = "获得3层[卦象]与1点灵气\n[再次行动]";
            c2.DescLv3 = "获得4层[卦象]与2点灵气\n[再次行动]";
            c2.Author = "示例";
            _cards.Add(c2);

            _selectedIndex = 0;
        }

        public bool Select(int index)
        {
            if (index < 0 || index >= _cards.Count) return false;
            _selectedIndex = index;
            return true;
        }

        public DiyCard CreateNew(string defaultAuthor)
        {
            var card = new DiyCard();
            card.Id = NextId();
            card.Name = DiyCard.ClampName("新仙牌" + (_cards.Count + 1).ToString(CultureInfo.InvariantCulture));
            card.Author = defaultAuthor ?? "";
            card.Normalize();
            _cards.Add(card);
            _selectedIndex = _cards.Count - 1;
            return card;
        }

        public DiyCard AddCard(DiyCard card)
        {
            if (card == null) return null;
            card.Normalize();
            if (string.IsNullOrEmpty(card.Id) || HasId(card.Id))
                card.Id = NextId();
            _cards.Add(card);
            _selectedIndex = _cards.Count - 1;
            return card;
        }

        public DiyCard DuplicateSelected()
        {
            DiyCard cur = SelectedCard;
            if (cur == null) return CreateNew("");
            DiyCard copy = cur.Clone(NextId());
            copy.Name = DiyCard.MakeDerivedName(cur.Name, "改");
            copy.Normalize();
            _cards.Add(copy);
            _selectedIndex = _cards.Count - 1;
            return copy;
        }

        public bool DeleteSelected()
        {
            if (_selectedIndex < 0 || _selectedIndex >= _cards.Count) return false;
            _cards.RemoveAt(_selectedIndex);
            if (_cards.Count == 0) _selectedIndex = -1;
            else if (_selectedIndex >= _cards.Count) _selectedIndex = _cards.Count - 1;
            return true;
        }

        public DiyJsonImportResult ImportJson(string json, bool replaceExisting)
        {
            DiyJsonImportResult res = DiyCardJson.Deserialize(json);
            if (!res.Ok) return res;

            if (replaceExisting)
            {
                _cards.Clear();
                _selectedIndex = -1;
            }

            for (int i = 0; i < res.Cards.Count; i++)
            {
                DiyCard card = res.Cards[i];
                card.Normalize();
                if (string.IsNullOrEmpty(card.Id) || HasId(card.Id))
                    card.Id = NextId();
                _cards.Add(card);
            }
            if (_cards.Count > 0)
                _selectedIndex = _cards.Count - 1;

            return res;
        }

        public string ExportSelectedJson(bool pretty)
        {
            DiyCard cur = SelectedCard;
            if (cur == null) return "{}";
            return DiyCardJson.SerializeCard(cur, pretty);
        }

        public string ExportAllJson(bool pretty)
        {
            return DiyCardJson.SerializePack(_cards, pretty);
        }

        public bool LoadFromStorageJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return false;
            DiyJsonImportResult res = ImportJson(json, true);
            if (res.Ok && _cards.Count > 0)
            {
                _selectedIndex = 0;
                return true;
            }
            return false;
        }

        public string BuildStorageJson(out bool truncatedWarning)
        {
            truncatedWarning = false;
            string compact = ExportAllJson(false);
            if (compact.Length > MaxPersistedChars)
                truncatedWarning = true;
            return compact;
        }

        bool HasId(string id)
        {
            for (int i = 0; i < _cards.Count; i++)
            {
                if (string.Equals(_cards[i].Id, id, System.StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        string NextId()
        {
            while (true)
            {
                string candidate = "diy_" + _nextIdSeq.ToString(CultureInfo.InvariantCulture);
                _nextIdSeq++;
                if (!HasId(candidate)) return candidate;
            }
        }
    }
}
