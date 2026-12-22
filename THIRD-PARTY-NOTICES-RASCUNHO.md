# THIRD-PARTY NOTICES — Origem (RASCUNHO)

> **RASCUNHO — NÃO PUBLICAR NESTE ESTADO.**
>
> Criado em 2026-12-11 a partir da proposta da seção 7 de
> `~/workspace/unity/hud-mobile/LICENCA-TEMPLATE.md` (auditoria de licenças do
> template e dos pacotes do projeto `origem`). Este arquivo fica na raiz do
> projeto, **fora de `Assets/`**, para não ser importado pelo Unity nem entrar
> em build enquanto estiver incompleto.
>
> Os trechos entre `[colchetes]` são **pendências**: textos integrais que
> ainda precisam ser inseridos a partir das fontes originais antes de
> qualquer distribuição pública/comercial. Resumo não cumpre
> MIT/Apache/BSD/Boost/OFL, e nenhum asset foi copiado para este rascunho.
> Isto é registro técnico de licenças, **não parecer jurídico**.

Este jogo foi feito com Unity e usa os componentes abaixo.

## 1. Multiplayer Third Person Gameplay Template 1.0.12 e pacotes Unity

Multiplayer Third person gameplay copyright © 2026 Unity Technologies ApS

Licensed under the Unity Companion License for Unity-dependent projects:
https://unity.com/legal/licenses/unity-companion-license

[PENDENTE: inserir o texto integral da Unity Companion License vigente na
data da publicação, arquivado com data. Atenção à divergência registrada na
auditoria: textos locais antigos são a v1.0 (Unity Technologies ApS, lei da
Dinamarca); o texto oficial atual consultado é a v1.4 (10.29.2024, Unity
Technologies SF, lei da Califórnia/EUA), e a cláusula 7 da licença diz que o
uso deve seguir a versão atualizada.]

Pacotes sob a mesma licença (copyright © Unity Technologies ApS /
Unity Technologies, anos conforme cada `LICENSE.md`):

- Animation Rigging 1.4.1
- Netcode for GameObjects 2.13.3
- Unity Transport 2.7.4
- Input System 1.20.1
- uGUI/TextMeshPro 2.0.0
- Cinemachine 3.1.7
- Universal Render Pipeline 17.3.0
- Timeline 1.8.13
- Visual Effect Graph 17.3.0
- AI Navigation 2.0.10
- Burst, Collections, Mathematics, Splines, Shader Graph, Profiling Core,
  Settings Manager, Test Framework (se aplicável ao build) e demais pacotes
  Companion da tabela da seção 4 de `LICENCA-TEMPLATE.md` que efetivamente
  forem no build.

[PENDENTE: confirmar contra o build real quais pacotes Companion vão no
pacote distribuído e ajustar esta lista; incluir o copyright de cada pacote
conforme o respectivo `LICENSE.md`.]

## 2. Serviços Unity (sujeitos aos termos de serviço, não a esta licença)

- Multiplayer Services (Relay/Lobby) 2.4.1, Authentication, QoS, Wire
- [Ads 4.16.4 / In-App Purchasing 4.14.2, se usados]

Unity Terms of Service: https://unity.com/legal/terms-of-service
Operate Terms: https://unity3d.com/legal/one-operate-services-terms-of-service

[PENDENTE: aceite dos Terms/Operate, conta/organização e cloud project,
custos e limites, privacidade/LGPD e política de privacidade do jogo — nada
disso consta de arquivo local. Divergência registrada: o `package.json` de
`com.unity.purchasing` declara "Unity Companion Package License v1.0", mas o
`LICENSE.md` do mesmo pacote remete aos Operate/IAP Terms; tratar como
serviço e confirmar se IAP for usado.]

## 3. Fonte LiberationSans — SIL Open Font License 1.1

[PENDENTE: inserir integralmente o texto de
`Assets/Core/TextMesh Pro/Fonts/LiberationSans - OFL.txt`
(© 2012 Red Hat, Inc., dados © 2010 Google Corporation, Reserved Font Name
"Liberation"). Não copiado neste rascunho por instrução expressa de não
copiar assets; a inserção integral é obrigatória antes de publicar.]

## 4. Componentes de terceiros dentro dos pacotes

[PENDENTE: copiar integralmente os `Third Party Notices.md` dos pacotes que
forem no build, a partir de `Library/PackageCache/`, incluindo:

- burst (LLVM)
- cinemachine (Clipper/Boost)
- render-pipelines.core
- render-pipelines.universal (FXAA/NVIDIA)
- services.multiplayer
- services.wire (websocket-sharp)
- services.authentication
- nuget.newtonsoft-json (Newtonsoft.Json)
- nuget.mono-cecil (Mono.Cecil)
- purchasing (Google Play Billing, se IAP for usado)
- 2d.tilemap e xr.legacyinputhelpers (se forem no build)
- multiplayer.tools (se for no build)

Excluir pacotes só de editor/teste que não vão no build: ide.rider,
ide.visualstudio, collab-proxy, ext.nunit, multiplayer.center,
multiplayer.playmode, searcher, services.deployment — confirmar contra o
build real. Nenhum desses textos foi copiado neste rascunho.]

## Pendências antes de publicar (checklist)

- [ ] **Plano/licença do Engine Unity do Fabio** — Personal/Pro, tetos de
      receita/financiamento, splash screen e marca "Made with Unity" se
      aplicável. Não consta de nenhum arquivo local e é **bloqueante para
      vender**: a Companion License expressamente não altera a licença do
      Engine (cláusula 2), e o uso do template só é permitido em conexão
      com conteúdo sob uma licença válida do Engine (cláusula 1).
- [ ] Texto integral e datado da Unity Companion License vigente inserido
      (seção 1) e lista de pacotes Companion conferida contra o build real.
- [ ] OFL 1.1 da LiberationSans inserida integralmente (seção 3).
- [ ] `Third Party Notices.md` integrais dos pacotes de runtime inseridos
      (seção 4), sem resumir MIT/Apache/BSD/Boost.
- [ ] Texto da Unity Package Distribution License arquivado se 2D
      Sprite/Tilemap ou Analytics legado forem no build (texto integral não
      encontrado localmente; só o cartão remetendo à URL oficial).
- [ ] Módulos builtin `com.unity.modules.*` (36, sem `LICENSE.md` no cache):
      confirmar na documentação oficial que são cobertos pela licença do
      Engine; não presumir texto.
- [ ] UGS/Relay/Lobby (e Ads/IAP se usados): aceite dos Terms/Operate,
      cloud project, custos/limites, privacidade/LGPD e política de
      privacidade do jogo (seção 2).
- [ ] Identidade do projeto: trocar o Standalone
      `com.Unity.MultiplayerThirdPersonGameplay` e revisar nome/ícone/loja
      sem marcas Unity (Android já é `com.fabio.origem`; marcas Unity não
      são licenciadas — cláusula 4 da Companion License).
- [ ] Decisão de onde os avisos finais ficam acessíveis: tela
      "Créditos/Licenças" no jogo e/ou arquivo de notices no pacote
      distribuído (cláusula 5: licença + copyright em todas as porções
      substanciais ou onde avisos são costumeiros). Só então remover o
      sufixo `-RASCUNHO` e este bloco de pendências.
- [ ] Repo: nunca commitar `Library/`, `Temp/`, o `.tgz` do template nem
      pacotes isolados; se o repo do jogo for público, manter o aviso do
      template e não apresentá-lo como kit/template reutilizável.
