# Telecomando Volumio

App Android che fa da telecomando per [Volumio](https://volumio.com):
play/pausa, stop, avanti, indietro e volume, con **vibrazione** (e, a scelta, un **bip**) a ogni tocco.
Mostra titolo, artista, album e qualità del brano in riproduzione.

- **Cerca** trova Volumio da solo sulla rete Wi-Fi (oppure scrivi l'indirizzo a mano).
- Funziona con qualsiasi sorgente di Volumio, plugin compresi (es. Monster Tube).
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
- **Cerca musica**: usa la ricerca di Volumio, quindi trova anche YouTube (Monster Tube) e
  Internet Archive con i FLAC per primi. Doppio clic = suona subito, tasto destro = in coda.
- **Mini telecomando** sempre in primo piano (menu Finestra).
- Tasti: Spazio, ← →, ↑ ↓, M e i tasti multimediali della tastiera.
