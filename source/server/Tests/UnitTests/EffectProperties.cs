using System;
using DOL.GS;

namespace DOL.Tests.Unit
{
    /// <summary>The properties an effect changes, as an array the tests can compare.</summary>
    internal static class EffectProperties
    {
        public static eProperty[] Of(eEffect effect)
        {
            Span<eProperty> properties = stackalloc eProperty[EffectHelper.MAX_PROPERTIES_PER_EFFECT];
            return properties[..EffectHelper.FillPropertiesFromEffect(effect, properties)].ToArray();
        }
    }
}
