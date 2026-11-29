# MeowKey

Un adorable chat de bureau pour Windows, assis à un petit bureau, qui tape en même temps que vous.
Chaque touche que vous pressez, il la presse de la bonne patte sur son propre clavier, sa souris
suit votre pointeur et, quand vous vous éloignez, il bâille, fait sa toilette et s'endort.

[English](README.md) · [فارسی](README.fa.md) · [Español](README.es.md) · **Français** · [Deutsch](README.de.md) · [Português](README.pt.md) · [Русский](README.ru.md) · [Türkçe](README.tr.md) · [العربية](README.ar.md) · [हिन्दी](README.hi.md) · [中文](README.zh.md) · [日本語](README.ja.md)

![Races](docs/images/breeds.png)

## Fonctionnalités

- **Tape avec vous** – la bonne patte appuie sur la touche correspondante, qui s'allume. Le clavier fait face au chat, en 3D : ses lettres vous apparaissent donc à l'envers.
- **Se sert de sa souris** – la mini-souris suit votre vrai pointeur ; les clics appuient sur le bon bouton et la molette tourne quand vous faites défiler.
- **Se comporte comme un vrai chat** – il cligne des yeux, respire, suit le pointeur du regard, penche la tête par curiosité, donne des coups de patte à un pointeur qui s'agite devant son nez, sursaute à un clic soudain, s'excite quand vous tapez vite, boude si vous cliquez frénétiquement, bâille, s'étire après la sieste, se lave la patte et le visage, ronfle, et ronronne en pétrissant quand vous lui caressez la tête.
- **Se promène sur votre écran** – activez *Se promener sur l'écran* et le chat quitte son bureau : il marche et court sur le haut de vos fenêtres et sur la barre des tâches, saute d'une fenêtre à l'autre, poursuit le pointeur, voyage sur une fenêtre que vous déplacez, tombe quand sa fenêtre se ferme et se roule en boule pour dormir. Attrapez-le et lancez-le : il retombe sur ses pattes.
- **Toutes sortes de chats** – 12 races, 15 robes, 14 accessoires, un sélecteur de couleur pour chaque partie, un bouton « chat au hasard » et vos propres chats enregistrés avec un nom.
- **Votre propre animal** – choisissez *À partir d'une photo* dans Réglages → Chat, tracez un cadre autour du visage de votre chat et cliquez sur l'un de ses yeux. MeowKey reprend les couleurs du pelage, la couleur des yeux et les marques propres au chat (rayures, masque, liste sur le front, museau et poitrail blancs, taches) sur le personnage, dans son style dessiné.
- **Nourriture, eau et litière** – posez des gamelles et une litière n'importe où sur l'écran (Réglages → Soins). Le chat a faim, soif et besoin de la litière de temps en temps ; il se lève, même de son bureau, s'y rend, mange, boit ou fait ses besoins, puis revient. Une gamelle vide ou une litière sale le pousse à demander avec une petite bulle ; il réclame aussi des câlins. Cliquez sur une gamelle pour la remplir.
- **Parlez-lui** – donnez un nom à votre chat et apprenez-lui à le reconnaître avec votre voix : quand vous l'appelez, il lève les yeux vers vous, content, et répond. Avec la caméra, faites coucou de la main (il vous répond d'un geste de la patte), passez lentement la main dans l'air pour le caresser, ou levez-la pour le soulever. Le micro et la caméra restent éteints tant que vous ne les activez pas (Réglages → Interaction).
- **Peut avoir peur** – un bruit soudain ou un grand mouvement brusque peut l'effrayer : oreilles plaquées, queue gonflée, il se détourne, crache peut-être, et en promenade il fait le gros dos. Cela n'arrive que de temps en temps, jamais pendant que vous le caressez, et de moins en moins si cela se répète (il s'habitue).
- **Mises à jour dans l'appli** – MeowKey vous prévient quand une nouvelle version sort et l'installe en un clic ; vos réglages et vos chats sont conservés.
- **Discret** – les clics traversent les zones vides, un mode verrouillé laisse passer tous les clics, taille et opacité réglables, toujours au premier plan, fond vert pour le streaming.
- **Mode confidentiel** – montre seulement quelle main a tapé, jamais la vraie touche.
- **Statistiques de frappe** – touches, clics et mots par minute (seuls des nombres sont enregistrés).
- **Très léger** – un seul exécutable natif, environ 25 Mo de RAM et bien moins de 1 % de processeur au repos.
- **12 langues** – anglais, persan, espagnol, français, allemand, portugais, russe, turc, arabe, hindi, chinois et japonais.

| | | |
|---|---|---|
| ![Frappe](docs/images/typing.png) | ![Souris](docs/images/mouse.png) | ![Bâillement](docs/images/yawn.png) |
| ![Toilette](docs/images/grooming.png) | ![Sommeil](docs/images/sleeping.png) | ![Accessoires](docs/images/accessories.png) |

![Promenade](docs/images/roaming.png)

## Installation

Téléchargez `MeowKey-Setup.exe` depuis la [dernière version](../../releases/latest) et lancez-le. Il s'installe pour l'utilisateur actuel uniquement (pas besoin de droits administrateur). Windows 10 ou 11, 64 bits.

Clic droit sur le chat ou sur son icône de la zone de notification pour le menu ; double-clic sur l'icône pour les réglages.

| Raccourci | Action |
|---|---|
| `Ctrl+Alt+L` | Verrouiller (les clics traversent le chat) |
| `Ctrl+Alt+P` | Mode confidentiel |
| `Ctrl+Alt+H` | Afficher / masquer |

## Confidentialité

**MeowKey n'est pas un keylogger.** Chaque touche ne sert qu'à faire bouger la patte du chat, sur
le moment. Il n'enregistre, ne garde ni n'envoie jamais ce que vous tapez : ni touches, ni texte, ni mots de
passe. Quand vous tapez dans un champ de mot de passe, le chat se cache les yeux avec ses pattes, n'affiche
plus vos touches et ne les compte même pas. Pour savoir que c'est un champ de mot de passe, il pose
seulement cette question oui/non à Windows ; il ne lit jamais le champ. Il ne garde que ses propres réglages
et quelques simples nombres (comme le nombre de touches du jour), dans `%AppData%\MeowKey` sur votre ordinateur.

MeowKey lit le clavier et la souris uniquement pour animer le chat. Les touches ne restent en mémoire que pendant l'image en cours et ne sont jamais journalisées, enregistrées ni envoyées. Les réglages, les statistiques (des nombres uniquement) et les chats enregistrés se trouvent dans `%AppData%\MeowKey`. La photo de votre animal est lue sur votre ordinateur uniquement pour en tirer les couleurs et les marques ; la photo elle-même n'est ni copiée ni conservée. En promenade, seules les positions des fenêtres sont lues, jamais leur contenu. Le micro et la caméra sont éteints par défaut ; si vous les activez, le son et les images ne restent qu'un instant en mémoire et ne sont jamais enregistrés ni envoyés, à part les caractéristiques de votre voix disant le nom du chat. La seule connexion réseau est vers GitHub, pour chercher des mises à jour (une fois par jour, désactivable).

## Pour les développeurs

Compiler depuis les sources, ajouter une langue, contribuer : voir le [README en anglais](README.md#build-from-source).

## Licence

[GNU General Public License v3.0](LICENSE)

Le miaulement a été enregistré par l'auteur du projet et le ronronnement est dans le domaine public ; voir [les crédits sonores](src/MeowKey.Core/Audio/Sounds/CREDITS.md).
