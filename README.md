# Telecomando Volumio

App Android che fa da telecomando per [Volumio](https://volumio.com):
play/pausa, stop, avanti, indietro e volume, con **vibrazione** (e, a scelta, un **bip**) a ogni tocco.
Mostra titolo, artista, album e qualità del brano in riproduzione.

- **Cerca** trova Volumio da solo sulla rete Wi-Fi (oppure scrivi l'indirizzo a mano).
- Funziona con qualsiasi sorgente di Volumio, plugin compresi (es. Monster Tube).
- Usa l'API REST di Volumio (`/api/v1/commands`, `/api/v1/getState`): non serve SSH né password.

## APK

Ogni modifica su `main` viene compilata da GitHub Actions: l'APK è nella pagina **Releases**.
