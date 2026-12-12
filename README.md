# Origem

Jogo de tiro em terceira pessoa para Android, feito em Unity 6000.3.10f1 a partir do template Multiplayer Third Person Gameplay, com HUD mobile próprio.

## O que esta versão contém (APK v3)

- HUD mobile completo: joystick virtual, minimapa, card de armas (principal + 2 secundárias + punho), mochila, personalização de layout/tamanho/transparência
- Atirar sem mirar (hip fire) com a arma na mão; atirar mirando continua funcionando
- Botão de tiro tipo joystick: segurar atira, arrastar gira a câmera
- Mover-se enquanto atira; corrida cancelada ao atirar/mirar ou mexer no joystick
- Soco quando desarmado (punho selecionado)
- Tela de loading simples com as etapas do carregamento
- Animações do Mixamo integradas (segurar/atirar/andar/correr/recarregar/agachar/pular com fuzil, pistola e soco)

## ⚠️ Assets binários não estão neste repositório

Este repositório contém apenas o código e os arquivos de texto do projeto (scripts, cenas, prefabs, materiais, configurações, Packages e ProjectSettings).

Os assets binários — cerca de **800 MB** de modelos FBX (incluindo as animações do Mixamo), texturas (PNG/TIF/EXR), áudios (WAV) e demais binários — **não foram enviados** por limite da ferramenta de envio usada (somente texto UTF-8, até 16 MiB por commit).

Sem esses arquivos o projeto **não abre completo** no Unity. A cópia completa do projeto, com todos os assets, fica localmente na máquina de desenvolvimento em `~/workspace/unity/projects/origem`, e o APK gerado desta versão é o `origem-hud-v3.apk`.

Para ter o projeto completo no GitHub, é necessário um `git push` a partir de uma máquina com acesso direto ao GitHub (por exemplo, com o GitHub Desktop), idealmente com Git LFS para os binários grandes.
