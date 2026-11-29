# MeowKey

Um gato fofo para a área de trabalho do Windows que se senta a uma mesinha e digita junto com você.
Cada tecla que você aperta, ele aperta com a pata certa no próprio tecladinho, o mouse dele segue o
seu ponteiro e, quando você se afasta, ele boceja, se lambe e cai no sono.

[English](README.md) · [فارسی](README.fa.md) · [Español](README.es.md) · [Français](README.fr.md) · [Deutsch](README.de.md) · **Português** · [Русский](README.ru.md) · [Türkçe](README.tr.md) · [العربية](README.ar.md) · [हिन्दी](README.hi.md) · [中文](README.zh.md) · [日本語](README.ja.md)

![Raças](docs/images/breeds.png)

## Recursos

- **Digita com você** – a pata certa aperta a tecla correspondente, que acende. O teclado fica de frente para o gato, em 3D, então as letras aparecem de cabeça para baixo para você.
- **Usa o mouse dele** – o mini mouse acompanha o seu ponteiro real; os cliques apertam o botão certo e a rodinha gira quando você rola.
- **Age como um gato de verdade** – pisca, respira, segue o ponteiro com os olhos, inclina a cabeça de curiosidade, dá patadas num ponteiro que balança na frente do rosto, se assusta com um clique repentino, fica animado quando você digita rápido, emburrado quando você clica sem parar, boceja, se espreguiça depois da soneca, lambe a pata e o rosto, ronca, e ronrona e amassa pãozinho quando você faz carinho na cabeça.
- **Passeia pela sua tela** – ative *Passear pela tela* e o gato sai da mesa: anda e corre pelo topo das janelas e pela barra de tarefas, pula de uma janela para outra, persegue o ponteiro, pega carona numa janela que você arrasta, cai quando a janela dele fecha e se enrola para dormir. Pegue-o e jogue: ele cai de pé.
- **Todo tipo de gato** – 12 raças, 15 pelagens, 14 acessórios, seletor de cor para cada parte, botão de gato aleatório e seus próprios gatos salvos com nome.
- **O seu próprio pet** – escolha *A partir de uma foto* em Configurações → Gato, desenhe um quadro em volta do rosto do seu gato e clique em um dos olhos. O MeowKey copia as cores do pelo, a cor dos olhos e as marcas do próprio gato (listras, máscara, mancha na testa, focinho e peito brancos, manchas) para o personagem, no estilo de desenho dele.
- **Comida, água e caixa de areia** – coloque potes e uma caixa de areia em qualquer lugar da tela (Configurações → Cuidados). O gato sente fome, sede e precisa da caixa de vez em quando; ele se levanta, até da mesa, vai até lá, come, bebe ou faz as necessidades e volta. Um pote vazio ou uma caixa suja faz ele pedir com um balãozinho; ele também pede carinho. Clique num pote para enchê-lo.
- **Converse com ele** – dê um nome ao seu gato e ensine-o a reconhecê-lo na sua voz: quando você chama, ele olha para você, contente, e responde. Com a câmera ligada, acene para dizer oi (ele acena de volta com a pata), passe a mão devagar no ar para fazer carinho ou levante a mão para erguê-lo. O microfone e a câmera ficam desligados até você ligá-los (Configurações → Interação).
- **Pode se assustar** – um barulho repentino ou um movimento grande e rápido pode assustá-lo: orelhas para trás, rabo eriçado, ele se vira, talvez bufe, e ao passear arqueia as costas. Isso só acontece de vez em quando, nunca enquanto você faz carinho, e cada vez menos se repetir logo (ele se acostuma).
- **Atualizações dentro do app** – o MeowKey avisa quando sai uma versão nova e a instala com um clique; suas configurações e gatos são mantidos.
- **Não atrapalha** – cliques atravessam áreas vazias, um modo travado deixa passar todos os cliques, tamanho e opacidade ajustáveis, sempre visível e tela verde para streaming.
- **Modo privado** – mostra só com qual mão você digitou, nunca a tecla real.
- **Estatísticas de digitação** – teclas, cliques e palavras por minuto (só os números são salvos).
- **Levíssimo** – um único executável nativo, cerca de 25 MB de RAM e bem abaixo de 1% de CPU em repouso.
- **12 idiomas** – inglês, persa, espanhol, francês, alemão, português, russo, turco, árabe, hindi, chinês e japonês.

| | | |
|---|---|---|
| ![Digitando](docs/images/typing.png) | ![Mouse](docs/images/mouse.png) | ![Bocejo](docs/images/yawn.png) |
| ![Se lambendo](docs/images/grooming.png) | ![Dormindo](docs/images/sleeping.png) | ![Acessórios](docs/images/accessories.png) |

![Passeando](docs/images/roaming.png)

## Instalação

Baixe o `MeowKey-Setup.exe` da [versão mais recente](../../releases/latest) e execute. Ele instala só para o usuário atual (não precisa de administrador). Windows 10 ou 11, 64 bits.

Clique com o botão direito no gato ou no ícone da bandeja para ver o menu; clique duas vezes no ícone para abrir as configurações.

| Atalho | Ação |
|---|---|
| `Ctrl+Alt+L` | Travar (os cliques atravessam o gato) |
| `Ctrl+Alt+P` | Modo privado |
| `Ctrl+Alt+H` | Mostrar / ocultar |

## Privacidade

**O MeowKey não é um keylogger.** Cada tecla serve só para mexer a pata do gato naquele instante.
Ele nunca registra, salva ou envia o que você digita: nem teclas, nem texto, nem senhas. Quando você digita
numa caixa de senha, o gato tapa os olhos com as patas, para de mostrar as teclas e nem sequer as conta.
Para saber que é uma caixa de senha, ele só faz ao Windows essa pergunta de sim ou não; nunca lê a caixa.
Ele só guarda as próprias configurações e alguns números simples (como quantas teclas você apertou hoje),
em `%AppData%\MeowKey` no seu computador.

O MeowKey lê o teclado e o mouse só para animar o gato. As teclas ficam na memória apenas durante o quadro atual e nunca são registradas, salvas ou enviadas. Configurações, estatísticas (só números) e gatos salvos ficam em `%AppData%\MeowKey`. A foto do seu pet é lida no seu computador só para pegar cores e marcas; a foto em si não é copiada nem guardada. Ao passear, só as posições das janelas são lidas, nunca o conteúdo. O microfone e a câmera vêm desligados; se você ligá-los, som e imagem ficam só um instante na memória e nunca são salvos nem enviados, exceto as características da sua voz dizendo o nome do gato. A única conexão com a internet é com o GitHub, para procurar atualizações (uma vez por dia, pode ser desligada).

## Para desenvolvedores

Compilar a partir do código, adicionar um idioma e contribuir: veja o [README em inglês](README.md#build-from-source).

## Licença

[GNU General Public License v3.0](LICENSE)

O miado foi gravado pelo autor do projeto e o ronronar é de domínio público; veja [os créditos de som](src/MeowKey.Core/Audio/Sounds/CREDITS.md).
