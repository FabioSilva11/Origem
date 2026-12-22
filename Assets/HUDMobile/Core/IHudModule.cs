using System;
using UnityEngine;

namespace Origem.HudMobile
{
    /// <summary>Um módulo do HUD mobile. Cada frente implementa um módulo em sua própria pasta.</summary>
    public interface IHudModule
    {
        /// <summary>Constrói os elementos do módulo dentro do root (área segura da tela, âncoras 0..1).</summary>
        void Build(RectTransform root);
    }

    /// <summary>Marca uma classe como módulo do HUD; o HudBootstrap a instancia automaticamente.</summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class HudModuleAttribute : Attribute
    {
        public int Order { get; }
        public HudModuleAttribute(int order = 0) { Order = order; }
    }
}
