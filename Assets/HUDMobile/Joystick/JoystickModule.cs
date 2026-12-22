using UnityEngine;
using UnityEngine.UI;

namespace Origem.HudMobile.Joystick
{
    /// <summary>
    /// Frente 5 — Joystick virtual (canto inferior esquerdo).
    ///
    /// Referência (1672×941): centro ~(215, 745) a partir do topo, diâmetro ~210 px
    /// (12,5% da largura). Convertido para âncora em fração de tela dentro da área
    /// segura: x = 215/1672 ≈ 0,1286; y (de baixo) = (941-745)/941 ≈ 0,2083.
    /// Tamanhos em px de referência — o CanvasScaler (ScaleWithScreenSize) escala
    /// para qualquer resolução/proporção paisagem.
    ///
    /// Hierarquia:
    ///   Joystick (210×210, ancorado por fração de tela)
    ///     TouchArea (290×290, invisível, recebe os toques — filtro circular)
    ///     Base (210×210, cinza-escuro semitransparente, contorno fino)
    ///     ArrowUp/Right/Down/Left (setinhas geradas por código)
    ///     Knob (82×82, cinza claro, móvel)
    /// Os visuais têm raycastTarget desligado: quem recebe o toque é só a
    /// TouchArea, então o joystick nunca rouba toques de botões/câmera fora
    /// do seu círculo de toque.
    /// </summary>
    [HudModule(50)]
    public sealed class JoystickModule : IHudModule
    {
        // Centro na referência, em fração de tela (y medido de baixo).
        private const float CenterAnchorX = 215f / 1672f;          // ≈ 0,1286
        private const float CenterAnchorY = (941f - 745f) / 941f;  // ≈ 0,2083

        private const float BaseDiameter = 210f;   // 12,5% da largura de referência
        private const float KnobDiameter = 82f;    // controle interno, como na referência
        private const float TouchDiameter = 290f;  // área de toque generosa (círculo)
        private const float ArrowRadius = 80f;     // distância das setinhas ao centro
        private const float ArrowSize = 30f;

        public void Build(RectTransform root)
        {
            var center = new Vector2(0.5f, 0.5f);

            RectTransform container = HudTheme.RectAt(root, "Joystick",
                new Vector2(CenterAnchorX, CenterAnchorY), center,
                new Vector2(BaseDiameter, BaseDiameter), Vector2.zero);

            // Área de toque invisível, maior que a base para o polegar não
            // precisar acertar o círculo exato. O VirtualJoystick filtra o
            // raycast para um círculo (ICanvasRaycastFilter), então os cantos
            // do quadrado não bloqueiam câmera/botões vizinhos.
            RectTransform touch = HudTheme.RectAt(container, "TouchArea",
                center, center, new Vector2(TouchDiameter, TouchDiameter), Vector2.zero);
            HudTheme.AddImage(touch, HudTheme.Circle, Color.clear, raycast: true);

            // Base circular semitransparente com contorno fino cinza-claro.
            RectTransform baseRect = HudTheme.RectAt(container, "Base",
                center, center, new Vector2(BaseDiameter, BaseDiameter), Vector2.zero);
            Image baseImage = HudTheme.AddImage(baseRect, JoystickSprites.Base, Color.white);

            // 4 setinhas de direção (chevrons gerados por código, girados).
            var arrowDirs = new[] { Vector2.up, Vector2.right, Vector2.down, Vector2.left };
            var arrowNames = new[] { "ArrowUp", "ArrowRight", "ArrowDown", "ArrowLeft" };
            var arrows = new Image[arrowDirs.Length];
            for (int i = 0; i < arrowDirs.Length; i++)
            {
                Vector2 dir = arrowDirs[i];
                RectTransform arrowRect = HudTheme.RectAt(container, arrowNames[i],
                    center, center, new Vector2(ArrowSize, ArrowSize), dir * ArrowRadius);
                // O sprite do chevron aponta para cima; gira para a direção.
                float angle = -Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                arrowRect.localRotation = Quaternion.Euler(0f, 0f, angle);
                arrows[i] = HudTheme.AddImage(arrowRect, JoystickSprites.Chevron,
                    VirtualJoystick.ArrowIdleColor);
            }

            // Controle interno móvel (cinza claro, como na referência).
            RectTransform knob = HudTheme.RectAt(container, "Knob",
                center, center, new Vector2(KnobDiameter, KnobDiameter), Vector2.zero);
            Image knobImage = HudTheme.AddImage(knob, JoystickSprites.Knob, Color.white);

            var joystick = touch.gameObject.AddComponent<VirtualJoystick>();
            joystick.Initialize(knob, baseImage, knobImage, arrows, arrowDirs);
        }
    }
}
