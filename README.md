# Origem

Jogo de tiro em terceira pessoa para Android, feito em Unity 6000.3.10f1 a partir do template Multiplayer Third Person Gameplay, com HUD mobile próprio.

## O que esta versão contém (v2 restaurado + botão de tiro arrastável, 2026-12-22)

- HUD mobile completo: joystick virtual, botões de ação, minimapa/contador, vida/inventário rápido, card de armas (principal + 2 secundárias + punho para desarmar), mochila, painel do jogador, kill feed, HUD de morte, personalização de layout/tamanho/transparência
- Mira alternada por toque (toggle); atirar exige mirar, como no template
- Câmera por arrastar na área livre da tela; crosshair fixa no centro (retículo do template)
- Botão de tiro arrastável: segurar atira contínuo (rifle) e arrastar o mesmo dedo gira a câmera, sem parar de andar com o joystick
- Movimentação do template: andar 3 m/s, correr 6 m/s, agachar, pular
- Multiplayer do template (Netcode for GameObjects)

A rodada da noite de 11→12/12/2026 (animações Mixamo, hip fire, velocidades novas, soco, tela de loading — APK v3) quebrou o projeto e foi descartada e excluída a pedido do Fabio. Esta árvore é o equivalente funcional ao APK v2, acrescido apenas do botão de tiro arrastável reimplementado e medido em 2026-12-22 (APK `origem-botao-arrastavel.apk`).

## ⚠️ Assets binários não estão neste repositório

Este repositório contém apenas o código e os arquivos de texto do projeto (scripts, cenas, prefabs, materiais, configurações, Packages e ProjectSettings).

Os assets binários — cerca de **800 MB** de modelos FBX, texturas (PNG/TIF/EXR), áudios (WAV) e demais binários — **não foram enviados** por limite da ferramenta de envio usada (somente texto UTF-8, até 16 MiB por commit).

Sem esses arquivos o projeto **não abre completo** no Unity. A cópia completa do projeto, com todos os assets, fica localmente na máquina de desenvolvimento em `~/workspace/unity/projects/origem`.

Para ter o projeto completo no GitHub, é necessário um `git push` a partir de uma máquina com acesso direto ao GitHub (por exemplo, com o GitHub Desktop), idealmente com Git LFS para os binários grandes.
