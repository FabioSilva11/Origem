PASTA DESTINO DOS FBX DO MIXAMO (jogo origem)
=============================================
Soltar aqui os 11 FBX baixados do Mixamo, JA RENOMEADOS para a convencao
abaixo (o nome original do Mixamo vai na tabela de
~/workspace/unity/hud-mobile/MIXAMO-IMPORT.md, nao no arquivo).
Download de cada clipe, um a um: Format = FBX for Unity (.fbx),
Skin = Without Skin, Frames per Second = 30,
Keyframe Reduction = None (sem reducao),
In Place marcado (quando a opcao aparecer; idle/reload as vezes nao
mostram - tudo bem, ja sao no lugar).

  Mixamo_RifleIdle.fbx      Mixamo_PistolIdle.fbx
  Mixamo_RifleWalk.fbx      Mixamo_PistolFire.fbx
  Mixamo_RifleRun.fbx       Mixamo_PistolReload.fbx
  Mixamo_RifleFire.fbx      Mixamo_RifleCrouch.fbx
  Mixamo_RifleWalkFire.fbx  Mixamo_RifleJump.fbx
  Mixamo_RifleReload.fbx

ATENCAO - "APLICAR" SO COM FBX PRESENTES E DENTRO DOS GATES G0-G7:
O script Assets/HUDMobile/Editor/MixamoImportSetup.cs ja foi corrigido
para Create From This Model nos FBX do Mixamo; o G6 foi conferido no
codigo e o compile-check de Editor passou. Isso NAO libera rodar
"Origem > Mixamo > 2 - Aplicar import settings" agora: hoje nao ha FBX
(login Adobe bloqueado, G0 vermelho). O "Aplicar" so roda com os FBX
presentes nesta pasta e dentro da sequencia dos gates G0-G7 abaixo
(G0-G2 antes; G3-G5 conferidos depois de aplicar; integracao so com
todos verdes, G7 incluido). Importar/aplicar settings NAO e integrar.
Regra que o script e o checklist aplicam: Rig Humanoid + Avatar
Definition = Create From This Model (avatar Humanoid proprio de cada
FBX Mixamo, para o retarget Mecanim - NUNCA Copy From Other Avatar em
FBX do Mixamo, nem do Armature.fbx nem de outro FBX do Mixamo).
O "1 - Validar (dry-run)" so confere nomes/presenca; ele nao substitui
os gates abaixo nem autoriza o "Aplicar".

GATES ANTES DE INTEGRAR (todos obrigatorios, G0-G7 - detalhe e registro
em ~/workspace/unity/hud-mobile/MIXAMO-IMPORT.md, secao "Gates antes de
integrar", e MIXAMO-RETARGET.md secao 5A). Importar para esta pasta NAO
e integrar: nenhum clipe Mixamo_* entra em controller antes de todos
verdes; gate vermelho bloqueia aquele clipe.
  G0 Origem licita: login Adobe feito pelo Fabio no site oficial;
     sem login, nada comeca (sem mirror/conta de terceiro/atalho).
  G1 Os 11 exatos: nomes Mixamo_*.fbx = nomes dos clipes, nome original
     registrado, nenhum fora da convencao; clipe 10 confirmado
     agachado PARADO (se for crouch walk, parar e avisar, nao renomear).
  G2 Settings de download por clipe: FBX for Unity, Without Skin,
     30 fps, Keyframe Reduction None, In Place onde aparece.
     Fora disso, baixar de novo - nao corrigir na mao no import.
  G3 Avatar proprio por FBX: Humanoid + Create From This Model nos 11,
     Configure sem osso obrigatorio faltando, T-Pose conferida; zero
     Copy From Other Avatar; Armature.fbx/Animator intocados.
  G4 Without Skin de verdade (expandindo o FBX, so clipe + avatar),
     escala ~1,8 m, pes em Y=0; Scale Factor manual so registrado.
  G5 Preview um a um: Loop Time conforme a tabela, Bake Into Pose
     (Rotation/Position Y/Position XZ; Body Orientation/Feet/Center
     of Mass), Mirror desligado, sem torcao/deriva XZ/salto de loop,
     Animation Events recriados onde exigidos.
  G6 Ferramenta coerente: MixamoImportSetup.cs corrigido para Create
     From This Model, conferido no codigo, compile-check de Editor
     aprovado; "Aplicar" so com FBX presentes e dentro da sequencia
     G0-G7 (sem FBX, nao rodar). G6 verde nao dispensa os demais gates.
  G7 Nao-regressao desenhada antes de ligar: plano de MIXAMO-RETARGET.md
     secoes 6-7 (UpperBodyHip indice 2, peso 0 mirando, pose interina
     desligada no mesmo build, mira/ADS e multiplayer) e rollback da
     secao 8 prontos antes do primeiro clipe ligado.

Checklist completo: ~/workspace/unity/hud-mobile/MIXAMO-IMPORT.md
Nao colocar aqui malha/personagem do Mixamo, nem FBX com outro nome
(o script ignora e relata qualquer arquivo fora da convencao).

----------------------------------------------------------------------
PROVENIENCIA - 4 FBX RECEBIDOS DO FABIO (2026-12-11, frente de importacao)
----------------------------------------------------------------------
Fabio enviou 4 FBX validos (origem: ~/workspace/user/files/), copiados
para esta pasta PRESERVANDO OS NOMES ORIGINAIS (decisao desta frente;
desvia da convencao Mixamo_* acima - G1 dos 11 continua aberto e os
gates G0-G7 acima NAO foram apagados nem dispensados). Importar nao e
integrar: nenhum clipe entra em AnimatorController/prefab nesta frente.

  X_Bot_Firing_Rifle_0_1ync.fbx     1861776 bytes
    sha256 e36e3ceecedb3ac3d0cd793baa834bc44a2d804ac043e9331e0ff2b0fce76898
  X_Bot_Rifle_Aiming_Idle_2_vj8i.fbx 2070576 bytes
    sha256 bf1858e9e34b86eb1180aaa7ca0d80f721bb9e51f98c5ccdec701d003c808345
  X_Bot_Strafe_3_ozd1.fbx           1822176 bytes
    sha256 fb5f3a8d51d0b24b84eb752d7e89e5c58806b00176bd3a82dc113cdd627d099b
  X_Bot_Punching_Bag_1_as8r.fbx     1997680 bytes
    sha256 84ac63ad97ea32f05c64d0daa8a330c700cb22a99e699b9f46b123b1b493c809

Hashes conferidos identicos entre origem e copia. Esqueleto
mixamorig:* presente nos 4. ATENCAO G2/G4: os 4 vieram COM skin/mesh
X_Bot (Beta_Surface/Beta_Joints, clusters mixamorig:*) - nao sao
"Without Skin". No import: Material Creation Mode = None e blend
shapes desligados; a mesh continua como sub-asset do FBX (o Unity nao
tem opcao de nao importar a mesh de um FBX) e NAO deve ser usada como
personagem - so clipe + avatar Humanoid proprio interessam. Se o gate
G4 for exigido ao pe da letra, baixar de novo Without Skin.

Import APLICADO e validado em batchmode (Unity 6000.3.10f1,
2026-12-12 00:53 UTC; licenca Personal reativada antes): os 4
*.fbx.meta contem o ModelImporter completo (animationType Human,
avatarSetup CreateFromThisModel, materialImportMode None,
importBlendShapes 0, globalScale 1, useFileUnits 1/fileScale 0,01,
loopTime 1). Por FBX: Rig Humanoid + Create From This Model (avatar
proprio mixamorig, nunca Copy de outro Mixamo nem do Armature.fbx),
Import Animation + Resample Curves, Anim. Compression Optimal,
Mirror desligado, Bake Into Pose em Rotation/Position Y/Position XZ
(Body Orientation/Feet/Center of Mass), Loop Time/Loop Pose nos 4
(tiro em rajada, idle de mira, strafe e socos repetidos sao
ciclicos), clipe renomeado para o nome do arquivo (sem extensao),
take unico 'mixamo.com' em cada um, 30 fps:
  X_Bot_Firing_Rifle_0_1ync      1,167 s (frames 0-35)
  X_Bot_Rifle_Aiming_Idle_2_vj8i 3,100 s (frames 0-93)
  X_Bot_Strafe_3_ozd1            1,067 s (frames 0-32)
  X_Bot_Punching_Bag_1_as8r      3,233 s (frames 0-97)
Avatar de cada FBX: isValid=True, isHuman=True, 52 ossos Humanoid
mapeados (obrigatorios todos; Spine2/UpperChest opcional nao
mapeado), esqueleto de 68 ossos. Escala: mesh Beta_Surface com
1,809 m de altura, pes em Y~0, Hips a ~0,94-1,00 m conforme a pose -
escala correta, sem Scale Factor manual. Clipes isHumanMotion=True,
isLooping=True, sem Animation Events; root motion assado na pose
(avgSpeed do clipe = 0; o take original do Strafe se deslocava
~1,19 m/s na diagonal, ou seja nao era In Place no download).
Retarget Mecanim esta pronto do lado do import; preview visual um a
um no personagem do template (G5), Events e integracao (G7) seguem
pendentes - nenhum controller/prefab/codigo foi alterado nesta
frente e nenhum APK foi gerado.
