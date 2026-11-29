# MeowKey

Un gato adorable para el escritorio de Windows que se sienta en una mesita y escribe contigo.
Cada tecla que pulsas la pulsa con la pata correcta en su propio teclado, su ratón sigue a tu
puntero y, cuando te alejas, bosteza, se acicala y se queda dormido.

[English](README.md) · [فارسی](README.fa.md) · **Español** · [Français](README.fr.md) · [Deutsch](README.de.md) · [Português](README.pt.md) · [Русский](README.ru.md) · [Türkçe](README.tr.md) · [العربية](README.ar.md) · [हिन्दी](README.hi.md) · [中文](README.zh.md) · [日本語](README.ja.md)

![Razas](docs/images/breeds.png)

## Funciones

- **Escribe contigo** – la pata correcta pulsa la tecla correspondiente, que se ilumina. El teclado mira al gato, en 3D, así que sus letras te aparecen al revés.
- **Usa su ratón** – el mini ratón se mueve con tu puntero real; los clics pulsan el botón correcto y la rueda gira al desplazarte.
- **Se comporta como un gato de verdad** – parpadea, respira, sigue el puntero con la mirada, ladea la cabeza por curiosidad, da zarpazos a un puntero que se agita delante de su cara, se sobresalta con un clic repentino, se emociona cuando escribes rápido, se enfurruña si haces clic sin parar, bosteza, se estira tras la siesta, se lava la pata y la cara, ronca, y ronronea y amasa cuando le acaricias la cabeza.
- **Pasea por tu pantalla** – activa *Pasear por la pantalla* y el gato deja su mesa: camina y corre por el borde superior de tus ventanas y la barra de tareas, salta de una ventana a otra, persigue el puntero, viaja sobre una ventana que arrastras, se cae cuando su ventana se cierra y se acurruca para dormir. Cógelo y lánzalo: cae de pie.
- **Todo tipo de gatos** – 12 razas, 15 pelajes, 14 accesorios, un selector de color para cada parte, un botón de gato al azar y tus propios gatos guardados con nombre.
- **Tu propia mascota** – elige *Desde una foto* en Ajustes → Gato, dibuja un recuadro alrededor de la cara de tu gato y haz clic en uno de sus ojos. MeowKey copia los colores del pelaje, el color de ojos y las marcas propias del gato (rayas, máscara, mancha en la frente, hocico y pecho blancos, manchas) en el personaje, con su estilo de dibujo.
- **Comida, agua y arenero** – pon cuencos y un arenero en cualquier parte de la pantalla (Ajustes → Cuidados). El gato tiene hambre, sed y necesita el arenero de vez en cuando; se levanta, incluso de su mesa, va hasta allí, come, bebe o hace sus cosas, y vuelve. Si un cuenco está vacío o el arenero sucio, lo pide con una burbuja; también pide mimos. Haz clic en un cuenco para rellenarlo.
- **Habla con él** – ponle nombre a tu gato y enséñale a reconocerlo con tu voz: cuando lo llamas, te mira, contento, y responde. Con la cámara encendida, salúdalo con la mano (te devuelve el saludo con la pata), mueve la mano despacio en el aire para acariciarlo o súbela para levantarlo. El micrófono y la cámara están apagados hasta que tú los actives (Ajustes → Interacción).
- **Puede asustarse** – un golpe fuerte o un movimiento grande y rápido puede asustarlo: orejas aplastadas, cola erizada, se gira, quizá bufa, y al pasear arquea el lomo. Solo pasa de vez en cuando, nunca mientras lo acaricias, y cada vez menos si se repite pronto (se acostumbra).
- **Actualizaciones dentro de la app** – MeowKey te avisa cuando hay una versión nueva y la instala con un clic; tus ajustes y gatos se conservan.
- **No molesta** – los clics atraviesan las zonas vacías, un modo de bloqueo deja pasar todos los clics, tamaño y opacidad ajustables, siempre encima y pantalla verde para streaming.
- **Modo privado** – solo muestra con qué mano escribiste, nunca la tecla real.
- **Estadísticas de escritura** – teclas, clics y palabras por minuto (solo se guardan los números).
- **Muy ligero** – un único ejecutable nativo, unos 25 MB de RAM y muy por debajo del 1 % de CPU en reposo.
- **12 idiomas** – inglés, persa, español, francés, alemán, portugués, ruso, turco, árabe, hindi, chino y japonés.

| | | |
|---|---|---|
| ![Escribiendo](docs/images/typing.png) | ![Ratón](docs/images/mouse.png) | ![Bostezo](docs/images/yawn.png) |
| ![Acicalándose](docs/images/grooming.png) | ![Durmiendo](docs/images/sleeping.png) | ![Accesorios](docs/images/accessories.png) |

![Paseando](docs/images/roaming.png)

## Instalación

Descarga `MeowKey-Setup.exe` de la [última versión](../../releases/latest) y ejecútalo. Se instala solo para el usuario actual (no hace falta ser administrador). Windows 10 u 11 de 64 bits.

Haz clic derecho en el gato o en su icono de la bandeja para ver el menú; doble clic en el icono para abrir los ajustes.

| Atajo | Acción |
|---|---|
| `Ctrl+Alt+L` | Bloquear (los clics atraviesan al gato) |
| `Ctrl+Alt+P` | Modo privado |
| `Ctrl+Alt+H` | Mostrar / ocultar |

## Privacidad

**MeowKey no es un keylogger.** Usa cada pulsación solo para mover la pata del gato en ese instante.
Nunca registra, guarda ni envía lo que escribes: ni teclas, ni texto, ni contraseñas. Cuando escribes en
un cuadro de contraseña, el gato se tapa los ojos con las patas, deja de mostrar tus teclas y ni siquiera
las cuenta. Para saber que es un cuadro de contraseña, solo hace a Windows esa pregunta de sí o no; nunca
lee el cuadro. Lo único que guarda son sus propios ajustes y unos pocos números (como cuántas teclas
pulsaste hoy), en `%AppData%\MeowKey` en tu propio equipo.

MeowKey lee el teclado y el ratón solo para animar al gato. Las teclas solo están en memoria durante el fotograma actual y nunca se registran, guardan ni envían. Los ajustes, estadísticas (solo números) y gatos guardados están en `%AppData%\MeowKey`. La foto de tu mascota se lee en tu ordenador solo para tomar colores y marcas; la foto en sí no se copia ni se guarda. Al pasear solo se leen las posiciones de las ventanas, nunca su contenido. El micrófono y la cámara están apagados por defecto; si los activas, el sonido y las imágenes solo están un instante en memoria y nunca se guardan ni se envían, salvo los rasgos de tu voz al decir el nombre del gato. La única conexión a internet es con GitHub para buscar actualizaciones (una vez al día, se puede desactivar).

## Para desarrolladores

Cómo compilar desde el código, añadir un idioma y contribuir: consulta el [README en inglés](README.md#build-from-source).

## Licencia

[GNU General Public License v3.0](LICENSE)

El maullido lo grabó el autor del proyecto y el ronroneo es de dominio público; ver [los créditos de sonido](src/MeowKey.Core/Audio/Sounds/CREDITS.md).
