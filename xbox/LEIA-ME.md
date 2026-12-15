# Rebirth / Godot UWP DX12 — motor v2

**Estado: motor compilado e MSIX de teste assinado. O Rebirth completo ainda não está jogável neste port.**

Esta entrega implementa um alvo UWP real no Godot 4.7.2, com CoreWindow e apresentação DirectX 12. A cena incluída usa os shaders originais da Morph Ball e da Power Bomb do Rebirth v1.5.9. A sequência de demonstração é sintética; não representa a simulação do jogo nem comprova paridade visual no console.

## Instalação do teste

1. Instale `SM-Rebirth-Godot-DX12-Teste-Motor-v2.msix` pelo Xbox Device Portal, no Dev Mode. O pacote é x64 e está assinado com certificado de desenvolvimento autoassinado.
2. O nome será **Rebirth - Teste Godot DX12**. A identidade é diferente da versão Recomp anterior: este teste pode coexistir com ela.
3. Nas opções do aplicativo no Dev Home, selecione o tipo **Game/Jogo**, para disponibilizar o orçamento de memória correspondente.
4. Abra o aplicativo. O resultado esperado é uma tela de diagnóstico, com Morph Ball e área de Power Bomb. Não há menu de partida nem ROM neste teste.

O certificado público `.cer` acompanha o pacote. A assinatura foi verificada localmente; isso não confirma que o console já instalou ou executou o programa.

| Botão | Operação esperada |
|---|---|
| A | Disparar demonstração da Power Bomb |
| B | Pausar/retomar a animação, mantendo o aplicativo aberto |
| X | Tocar um tom curto para conferir o áudio |
| Y | Alternar as duas cores da Morph Ball |
| LB | Alternar iluminação |
| Menu | Gravar e reler um arquivo de teste em LocalState |

A tela mostra FPS, controles conectados e, quando disponível, uso/limite de memória informado pelo Windows. **O consumo no Xbox ainda não foi medido; não há garantia de desempenho ou de uso máximo de 5 GB.**

## Diagnóstico

Na pasta LocalState deste aplicativo, pelo explorador de arquivos do Device Portal:

- `rebirth-boot.log`: erros nativos de inicialização.
- `rebirth-engine.log` e `godot.log`: mensagens do motor, adaptador gráfico, compilação de shaders e falhas.
- `motor-test.json`: renderizador, resolução, memória, FPS e controles.
- `motor-save-test.json`: arquivo produzido pelo botão Menu.

Se o aplicativo fechar antes da cena, esses arquivos, quando gerados, indicam onde a inicialização parou. Pode não haver arquivo se o carregador rejeitar o executável antes da entrada do aplicativo.

## O que foi implementado

- Inicialização WinRT/IFrameworkView, CoreWindow, eventos de ativação, fechamento e suspensão/retomada.
- DisplayServer UWP com RenderingDevice e compositor RD reais; `CreateSwapChainForCoreWindow`, sem D3D11, Vulkan ou OpenGL no binário UWP.
- Controles via Windows.Gaming.Input; áudio via XAudio2; arquivos do pacote e `user://` em LocalFolder.
- Carregamento de bibliotecas restrito ao pacote com `LoadPackagedLibrary`.
- Caminhos UWP em ICU, glslang, websocket e acesso a arquivos; seleção de API e bibliotecas adequadas durante a compilação.
- Consulta do orçamento de memória por Windows.System.MemoryManager.
- Registro de falhas e teste isolado de efeitos, áudio, controle e persistência.

O alvo contém código experimental. Resolução/DPI, perda do dispositivo gráfico, suspensão prolongada, foco, áudio e controle ainda exigem confirmação no Xbox.

## Bloqueio da versão completa

O `Engine.dll` fornecido na release Windows do Rebirth é NativeAOT para Windows desktop. A inspeção encontrou dependências não atendidas pela biblioteca de importação UWP usada nesta compilação, incluindo `VirtualAllocExNuma`, `CreateMemoryResourceNotification` e `SetXStateFeaturesMask`.

Isso **não é corrigido pela assinatura do MSIX**. É necessário adaptar/compilar o runtime .NET NativeAOT e os acessos de plataforma do jogo para UWP, ou integrar um runtime comprovadamente compatível. Em particular, `SetXStateFeaturesMask` participa da captura do contexto das threads para o coletor de lixo; substituí-la por um retorno fictício comprometeria a execução.

Não foi incluída a DLL desktop incompatível neste teste. Os dados extraídos da ROM e o código original do jogo permanecem no pacote de preparação v1; o arquivo original de fontes do Rebirth também acompanha este checkpoint. Não se trata de uma nova versão jogável do Recomp anterior.

## Verificações realizadas

| Verificação | Resultado | Limite |
|---|---|---|
| Compilação do Godot UWP x64 com LLVM-MinGW UWP | Passou | Compilação cruzada no Linux |
| Arquitetura PE, AppContainer e manifesto | Passou | Inspeção estática |
| Assinatura e integridade do MSIX | Passou | osslsigncode e Microsoft MSIX SDK |
| Carregamento da cena e ações de teste | Passou | Godot 4.7.2 Linux, headless, áudio Dummy |
| Gravação e leitura local da cena | Passou | Linux; LocalFolder no Xbox ainda não executado |
| Renderização dos shaders em DX12 | Não executada | Requer execução no Xbox/Windows UWP |
| Som, controle físico, suspensão e limite de RAM | Não executada | Requer console |
| Rebirth completo / NativeAOT UWP | Pendente | Runtime desktop ainda incompatível |

O teste final headless terminou sem erros e sem avisos de objetos vazados. Uma tentativa de abrir um servidor gráfico local não pôde criar sockets neste ambiente, portanto não foi possível produzir uma captura renderizada. Não há captura apresentada como se fosse do Xbox.

## Continuação do desenvolvimento

1. Validar o MSIX do motor no Xbox e corrigir eventuais falhas de carregamento/renderização pelos logs.
2. Adaptar o runtime NativeAOT e recompilar a biblioteca C# do Rebirth; validar a coleta de lixo e o contexto das threads sem substituições fictícias de API.
3. Integrar o PCK original, assets, salvamento, menus e controles do jogo.
4. Medir memória e desempenho em cenas reais, incluindo os efeitos 3D, e gerar o MSIX jogável.

Veja `BUILD.md`, `godot-uwp.patch` e `reports/` para reproduzir e continuar o trabalho. Este checkpoint preserva a implementação; não marca os itens pendentes como concluídos.
