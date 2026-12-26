using Elapsong.Core;
using UnityEngine;

namespace Elapsong
{
    /// <summary>Editable copy of every tuning number. The game uses the asset at Resources/GameBalance when it exists.</summary>
    [CreateAssetMenu(menuName = "Elapsong/Game Balance")]
    public sealed class GameBalanceConfig : ScriptableObject { public Balance balance = Balance.Default(); }
}
