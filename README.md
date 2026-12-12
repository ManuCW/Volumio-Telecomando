# Telecomando Volumio

App Android che fa da telecomando per [Volumio](https://volumio.com):
play/pausa, stop, avanti, indietro e volume, con **vibrazione** (e, a scelta, un **bip**) a ogni tocco.
Mostra titolo, artista, album e qualità del brano in riproduzione.

- **Cerca** trova Volumio da solo sulla rete Wi-Fi (oppure scrivi l'indirizzo a mano).
- Funziona con qualsiasi sorgente di Volumio, plugin compresi (es. Monster Tube).
- **Ricerca vocale**: tasto con il microfono accanto alla barra di ricerca, in Monster Tube e in Monster Radio (usa la dettatura di Windows, Windows+H).
- Tasto **Sintonizza radio**: apre le radio in FLAC del plugin **Monster Radio** (Consigliate, Hi-Res, Generi, Paesi) e le fa suonare con un doppio clic. Serve il plugin Monster Radio installato su Volumio.
- Usa l'API REST di Volumio (`/api/v1/commands`, `/api/v1/getState`): non serve SSH né password.

## APK

Ogni modifica su `main` viene compilata da GitHub Actions: l'APK è nella pagina **Releases**.

## Programma per Windows

Nella cartella `windows/` c'è il telecomando anche per **Windows 10 e 11**: un solo file `.exe`,
da aprire con un doppio clic, senza installare niente. Si scarica dalla pagina **Releases**
(`VolumioTelecomando_Windows_VERSIONE_DATA_ORA.exe`).

- Si collega da solo a **volumio.local**; se non risponde cerca Volumio sulla rete.
- Copertina, titolo, qualità, play/pausa, brano precedente/successivo, stop.
- Volume: tocco = 2 punti, tenendo premuto accelera; barra del volume e tasto muto.
- **Cerca musica**: YouTube e Internet Archive (con i FLAC per primi; si può scegliere MP3).
  Doppio clic = suona subito, tasto destro = in coda o tutto l'album.
- **Buffer sul PC** per Internet Archive: il PC scarica il brano e lo passa a Volumio dalla rete
  di casa, così la musica non va a pezzi (il programma deve restare aperto; la prima volta
  Windows chiede di consentire l'accesso alla rete: rispondere **Consenti**).

> **Importante — per YouTube serve Monster Tube.** Volumio da solo non sa suonare YouTube:
> per cercare e ascoltare i brani di YouTube bisogna avere il plugin **Monster Tube** installato
> su Volumio ([Monster-tube-installer](https://github.com/ManuCW/Monster-tube-installer)).
> Internet Archive invece funziona per tutti, anche senza nessun plugin.
- **Mini telecomando** sempre in primo piano (menu Finestra).
- Tasti: Spazio, ← →, ↑ ↓, M e i tasti multimediali della tastiera.

## Novità app Android 1.6
- Tasti Monster Tube e Monster Radio nella pagina principale, con le loro schermate: ricerca arrotondata, microfono (riconoscimento vocale di Android), elenco delle radio numerato. La musica suona sempre su Volumio.
- Tasto play bluette, tasti più in alto, volume più compatto.
- Info con l'autore.
