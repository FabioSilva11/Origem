using System;
using System.Collections.Generic;
using UnityEngine;

namespace Origem.HudMobile.Customize
{
    /// <summary>
    /// Layout personalizado de UM elemento do HUD: deslocamento (offset) em px
    /// de canvas de referência (1672×941) a partir da posição original do
    /// elemento + escala relativa ao tamanho original (1 = padrão) + opacidade
    /// (alpha, 1 = totalmente opaco; o slider "Opacidade" da tela de
    /// personalização — pedido do Fabio, fase 2).
    /// Offset/escala relativos (e não posição absoluta) fazem o layout
    /// sobreviver a mudanças de resolução/proporção/safe area: as âncoras
    /// originais de cada módulo continuam valendo, só somamos o deslocamento.
    /// </summary>
    public struct HudElementLayout
    {
        public Vector2 Offset;
        public float Scale;
        public float Alpha;

        public HudElementLayout(Vector2 offset, float scale, float alpha = 1f)
        {
            Offset = offset;
            Scale = scale;
            Alpha = alpha;
        }

        public static HudElementLayout Default =>
            new HudElementLayout(Vector2.zero, 1f, 1f);

        public bool IsDefault =>
            Mathf.Abs(Offset.x) < 0.01f && Mathf.Abs(Offset.y) < 0.01f &&
            Mathf.Abs(Scale - 1f) < 0.001f && Mathf.Abs(Alpha - 1f) < 0.001f;
    }

    /// <summary>
    /// Persistência do layout personalizado do HUD (Frente 7, fase 2).
    /// Guarda offset+escala+opacidade por id de elemento em PlayerPrefs
    /// (chaves "HudMobile.Layout.v1.&lt;id&gt;.x/.y/.s/.a"; layouts salvos antes
    /// da opacidade não têm ".a" e leem 1 = opaco). Quem aplica no HUD é o
    /// <see cref="HudCustomizeController"/>, que localiza os elementos por
    /// nome/caminho na hierarquia (ver <see cref="HudElementCatalog"/>) sem
    /// editar os módulos das outras frentes.
    /// </summary>
    public static class HudLayoutStore
    {
        /// <summary>Menor escala permitida (60% do tamanho original).</summary>
        public const float MinScale = 0.60f;

        /// <summary>Maior escala permitida (160% do tamanho original).</summary>
        public const float MaxScale = 1.60f;

        /// <summary>
        /// Menor opacidade permitida (15%): o controle fica bem transparente,
        /// mas nunca some de vez a ponto de o jogador não achá-lo para tocar
        /// (nem de perdê-lo na tela de personalização).
        /// </summary>
        public const float MinAlpha = 0.15f;

        /// <summary>Maior opacidade permitida (100% = totalmente opaco).</summary>
        public const float MaxAlpha = 1f;

        private const string KeyPrefix = "HudMobile.Layout.v1.";

        /// <summary>Disparado quando um layout é gravado/removido (id do elemento).</summary>
        public static event Action<string> Changed;

        /// <summary>Layout salvo do elemento, ou o padrão se nunca foi personalizado.</summary>
        public static HudElementLayout Get(string elementId)
        {
            if (string.IsNullOrEmpty(elementId)) return HudElementLayout.Default;
            string key = KeyPrefix + elementId;
            if (!PlayerPrefs.HasKey(key + ".s")) return HudElementLayout.Default;
            var layout = new HudElementLayout(
                new Vector2(
                    PlayerPrefs.GetFloat(key + ".x", 0f),
                    PlayerPrefs.GetFloat(key + ".y", 0f)),
                PlayerPrefs.GetFloat(key + ".s", 1f),
                PlayerPrefs.GetFloat(key + ".a", 1f));
            return Sanitize(layout);
        }

        public static bool HasSavedLayout(string elementId)
        {
            return !string.IsNullOrEmpty(elementId) &&
                   PlayerPrefs.HasKey(KeyPrefix + elementId + ".s");
        }

        /// <summary>
        /// Grava o layout do elemento (sem forçar PlayerPrefs.Save; chame
        /// <see cref="Save"/> ao fechar a tela). Layout padrão apaga as chaves,
        /// para "restaurar" não deixar resíduo.
        /// </summary>
        public static void Set(string elementId, HudElementLayout layout)
        {
            if (string.IsNullOrEmpty(elementId)) return;
            layout = Sanitize(layout);
            string key = KeyPrefix + elementId;
            if (layout.IsDefault)
            {
                PlayerPrefs.DeleteKey(key + ".x");
                PlayerPrefs.DeleteKey(key + ".y");
                PlayerPrefs.DeleteKey(key + ".s");
                PlayerPrefs.DeleteKey(key + ".a");
            }
            else
            {
                PlayerPrefs.SetFloat(key + ".x", layout.Offset.x);
                PlayerPrefs.SetFloat(key + ".y", layout.Offset.y);
                PlayerPrefs.SetFloat(key + ".s", layout.Scale);
                PlayerPrefs.SetFloat(key + ".a", layout.Alpha);
            }
            Changed?.Invoke(elementId);
        }

        /// <summary>Opacidade salva do elemento (1 se nunca personalizado).</summary>
        public static float GetAlpha(string elementId)
        {
            return Get(elementId).Alpha;
        }

        /// <summary>
        /// Grava só a opacidade do elemento, preservando offset/escala salvos
        /// (uso programático/testes; na tela quem manda é o controlador, que
        /// mantém a prévia e só persiste no Salvar).
        /// </summary>
        public static void SetAlpha(string elementId, float alpha)
        {
            if (string.IsNullOrEmpty(elementId)) return;
            HudElementLayout layout = Get(elementId);
            layout.Alpha = alpha;
            Set(elementId, layout);
        }

        /// <summary>Remove o layout salvo de um elemento (volta ao padrão).</summary>
        public static void Reset(string elementId)
        {
            Set(elementId, HudElementLayout.Default);
        }

        /// <summary>
        /// Apaga um eventual layout "crosshair" gravado por uma versão
        /// anterior, em que a mira central ainda era personalizável
        /// (tamanho/opacidade). Correção do Fabio (2026-12-11): a mira fica
        /// FORA do sistema de personalização — sempre no centro, tamanho e
        /// opacidade padrão — então offset/escala/alpha antigos dela são
        /// removidos das PlayerPrefs e nunca aplicados. Chamado na
        /// construção do controlador, antes de qualquer leitura de layout.
        /// </summary>
        public static void PurgeLegacyCrosshairLayout()
        {
            PurgeLegacyLayout("crosshair");
        }

        /// <summary>
        /// Apaga o layout salvo de um id que saiu do catálogo (ex.:
        /// "slot-weapon", removido na fase 3 quando o SlotArma do
        /// inventário rápido deixou de existir), p/ não deixar resíduo
        /// nas PlayerPrefs nem reaplicar se o id um dia voltar com outro
        /// significado. Chamado na construção do controlador.
        /// </summary>
        public static void PurgeLegacyLayout(string elementId)
        {
            if (!HasSavedLayout(elementId)) return;
            Reset(elementId);
            Save();
        }

        /// <summary>Remove os layouts salvos de todos os ids informados.</summary>
        public static void ResetAll(IEnumerable<string> elementIds)
        {
            if (elementIds == null) return;
            foreach (string id in elementIds) Reset(id);
        }

        /// <summary>Persiste em disco (PlayerPrefs.Save).</summary>
        public static void Save()
        {
            PlayerPrefs.Save();
        }

        /// <summary>
        /// Saneia valores vindos de PlayerPrefs/arrasto: NaN/infinito viram
        /// padrão (Mathf.Clamp(NaN) devolve NaN e quebraria o RectTransform),
        /// a escala é limitada a [<see cref="MinScale"/>, <see cref="MaxScale"/>]
        /// e a opacidade a [<see cref="MinAlpha"/>, <see cref="MaxAlpha"/>].
        /// </summary>
        public static HudElementLayout Sanitize(HudElementLayout layout)
        {
            float x = IsFinite(layout.Offset.x) ? layout.Offset.x : 0f;
            float y = IsFinite(layout.Offset.y) ? layout.Offset.y : 0f;
            float scale = IsFinite(layout.Scale) ? layout.Scale : 1f;
            float alpha = IsFinite(layout.Alpha) ? layout.Alpha : 1f;
            return new HudElementLayout(
                new Vector2(x, y),
                Mathf.Clamp(scale, MinScale, MaxScale),
                Mathf.Clamp(alpha, MinAlpha, MaxAlpha));
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
