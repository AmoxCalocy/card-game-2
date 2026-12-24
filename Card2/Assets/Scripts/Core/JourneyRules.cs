using System;
using UnityEngine;

namespace OneJourney.Core
{
    [Serializable]
    public sealed class JourneyRules
    {
        private static JourneyRules _current;
        public static JourneyRules Current => _current ?? (_current =
            JsonUtility.FromJson<JourneyRules>(Resources.Load<TextAsset>("Configs/JourneyRules").text));

        [Serializable]
        public sealed class MapLayer
        {
            public string[] Nodes;
        }

        public MapLayer[] MapLayers;
        public int ActiveLimit;
        public int ReserveLimit;
        public int CopyLimit;
        public int InitialSlots;
        public int PlainsBossSlots;
        public int JungleEliteSlots;
        public int EventWeight;
        public int DeclinedRecruitmentWeightPercent;
        public int DuplicateWealth;
        public int DeletePrice;
        public int UpgradePrice;
        public Upgrade[] Upgrades;

        [Serializable]
        public sealed class Upgrade
        {
            public string Id;
            public int Index;
            public int[] Amounts;
            public int RelieveFatigue;
            public bool SecondParameter;
            public string Text;
        }
    }
}
