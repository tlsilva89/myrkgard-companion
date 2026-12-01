using AionFlex.Core.Interfaces;
using AionFlex.Core.Models;

namespace AionFlex.Linux.Hosting.Licensing;

/// <summary>
/// IFeatureGate provisório do port: comporta-se exatamente como o plano gratuito do original
/// (EntitlementSnapshot.Free → nenhuma Feature liberada). Regra 1 do projeto: nenhum recurso pago
/// aparece sem o entitlement real. Será substituído pelo EntitlementService original quando o
/// login/licença estiverem ligados (ADR-004, backlog B-045).
/// </summary>
public sealed class FreeTierFeatureGate : IFeatureGate
{
    public string CurrentTier => "free";
    public bool IsProBoundElsewhere => false;

    public event EventHandler<EntitlementSnapshot>? TierChanged { add { } remove { } }

    public bool IsEnabled(Feature feature) => false;
}
