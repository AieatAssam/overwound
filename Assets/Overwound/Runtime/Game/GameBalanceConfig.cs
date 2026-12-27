using Overwound.Core;
using UnityEngine;

namespace Overwound
{
    /// <summary>Editable copy of every tuning number. The game uses the asset at Resources/GameBalance when it exists.</summary>
    [CreateAssetMenu(menuName = "Overwound/Game Balance")]
    public sealed class GameBalanceConfig : ScriptableObject { public Balance balance = Balance.Default(); }
}
