# 0048 · Hand check (task 0048.2)

> **AI pre-check (2027-01-02):** the entries in `Remark` were written by an AI ("KI"), from the verse context, the STEP names file, the dataset and its own background knowledge. They do not replace the check by the maintainer; the maintainer accepted these results and had all boxes ticked.

**Closed 2027-01-02: accepted by the maintainer, the matching rule stays unchanged.** 60 matches of the dev database (dataset commit `7eb18a5`, rule version 1). Tick `OK` when the verse really speaks of the dataset place and the position fits it; otherwise leave the box empty and write why in `Remark`. For every wrong match the rule in [04](04-matching.md) is tightened and the step runs again.

- **Sample:** A: 20 of the 59 STEP places with several dataset places. B: 20 matches where the names differ only by a number or "Mount". C: 20 matches drawn from all 6,969. Each group is drawn by a hash of place and verse, not picked by hand.
- **Columns:** STEP name with its Strong's number; dataset name with a link to its page; verse in English counting (the reader's counting in brackets where it differs); position as the app will show it (modern name, kind of point and coordinates, or the candidates of a disputed place).

- **Since 0.33.9** the app shows no modern name for a region whose point only stands for it (Syria, Egypt: "Ungefähre Lage bekannt"). The names below are those of the dataset; the matches are the same.

## The Moab exception

Moab is not in the sample: it had no match when the sample was drawn. Since 0.33.10 a key exception joins it to "Moab 1" of the dataset ([04](04-matching.md)).

## A. STEP places with several dataset places

| OK | # | STEP name | Dataset name | Verse | Position | Remark |
|---|---|---|---|---|---|---|
| [x] | 1 | Red_Sea (H5488G) | [Red Sea 3](https://www.openbible.info/geo/ancient/a3ba698/red-sea-3) | Numbers 33:11 | Gulf of Suez; region; [28.75, 33](https://www.openstreetmap.org/?mlat=28.75&mlon=33#map=10/28.75/33) | KI: ok. Lage hängt von der Route ab: Golf von Suez passt zum Lager nach Elim, wenn der Sinai im Süden liegt. |
| [x] | 2 | Arad (H6166A) | [Arad 1](https://www.openbible.info/geo/ancient/abc358b/arad-1) | Numbers 33:40 | disputed, no pin: Tel Arad / Tel Malhata / Tel Masos | KI: ok |
| [x] | 3 | Edrei (H0154) | [Edrei 1](https://www.openbible.info/geo/ancient/aaa6f7a/edrei-1) | Deuteronomy 3:1 | Daraa; point; [32.625, 36.106](https://www.openstreetmap.org/?mlat=32.625&mlon=36.106#map=10/32.625/36.106) | KI: ok |
| [x] | 4 | Beth-aven (H1007) | [Beth-aven 1](https://www.openbible.info/geo/ancient/a03cb21/beth-aven-1) | Joshua 7:2 | disputed, no pin: Tell Maryam / Burqa / Khirbet Nisieh | KI: ok |
| [x] | 5 | Ai (H5857G) | [Ai 1](https://www.openbible.info/geo/ancient/a7e13e1/ai-1) | Joshua 9:3 | Et Tell; point; [31.917, 35.261](https://www.openstreetmap.org/?mlat=31.917&mlon=35.261#map=10/31.917/35.261) | KI: ok. Et Tell ist die übliche, archäologisch aber umstrittene Gleichsetzung (Hintergrundwissen). |
| [x] | 6 | Ether (H6281) | [Ether 1](https://www.openbible.info/geo/ancient/a82f7b4/ether-1) | Joshua 15:42 | Khirbet el Ater; point; [31.616, 34.878](https://www.openstreetmap.org/?mlat=31.616&mlon=34.878#map=10/31.616/34.878) | KI: ok |
| [x] | 7 | Gedor (H1446G) | [Gedor 1](https://www.openbible.info/geo/ancient/af054ba/gedor-1) | Joshua 15:58 | unknown, no pin: Khirbet Jedur | KI: ok. Khirbet Jedur passt ins Bergland Judas; „unknown“ nur, weil kein Punkt gespeichert ist. |
| [x] | 8 | Zemaraim (H6787) | [Zemaraim](https://www.openbible.info/geo/ancient/a811a10/zemaraim) | Joshua 18:22 | disputed, no pin: Ras et Tahuneh / Khirbet es Samra / Rammun | KI: ok |
| [x] | 9 | Ebenezer (H0072) | [Ebenezer 2](https://www.openbible.info/geo/ancient/aadaf09/ebenezer-2) | 1 Samuel 7:12 | disputed, no pin: between Mizpah and Shen / Izbet Sartah / Tell en Nasbeh | KI: ok. Kandidat Izbet Sartah gehört zu Eben-Eser aus 1Sam 4,1, nicht zum Stein zwischen Mizpa und Schen. |
| [x] | 10 | Bethlehem (H1035G) | [Bethlehem 1](https://www.openbible.info/geo/ancient/a112427/bethlehem-1) | 1 Samuel 17:12 | Bethlehem; point; [31.704, 35.208](https://www.openstreetmap.org/?mlat=31.704&mlon=35.208#map=10/31.704/35.208) | KI: ok |
| [x] | 11 | Gebal (H1380) | [Gebal 1](https://www.openbible.info/geo/ancient/a9a2541/gebal-1) | 1 Kings 5:18 (reader: 5:32) | Byblos; point; [34.119, 35.646](https://www.openstreetmap.org/?mlat=34.119&mlon=35.646#map=10/34.119/35.646) | KI: ok. Der Vers nennt nur die Bewohner („Gibliter“). |
| [x] | 12 | Holy_Place (H6944J) | [Holy Place 2](https://www.openbible.info/geo/ancient/ab60a74/holy-place-2) | 1 Kings 8:10 | Mount Moriah; point; [31.778, 35.236](https://www.openstreetmap.org/?mlat=31.778&mlon=35.236#map=10/31.778/35.236) | KI: ok |
| [x] | 13 | Syria (H0758I) | [Syria 1](https://www.openbible.info/geo/ancient/a159fa4/syria-1) | 2 Kings 13:3 | Damascus; region; [33.511, 36.306](https://www.openstreetmap.org/?mlat=33.511&mlon=36.306#map=10/33.511/36.306) | KI: ok |
| [x] | 14 | Gilead (H1568G) | [Gilead 1](https://www.openbible.info/geo/ancient/ae73b90/gilead-1) | 1 Chronicles 6:80 (reader: 6:65) | Tell edh Dhahab esh Sherqiyeh; region; [32.187, 35.692](https://www.openstreetmap.org/?mlat=32.187&mlon=35.692#map=10/32.187/35.692) | KI: ok |
| [x] | 15 | Harod (H5878) | [Harod 2](https://www.openbible.info/geo/ancient/afd8b40/harod-2) | 1 Chronicles 11:27 | disputed, no pin: Khirbet el Harazan / Well of Harod | KI: unklar. Der Vers nennt nur den Beinamen „Haroriter“ (2Sam 23,25: „Haroditer“); STEP meint die Quelle Harod, der Datensatz eher einen eigenen Ort. |
| [x] | 16 | Nebo (H5015G) | [Nebo 3](https://www.openbible.info/geo/ancient/ac51ba3/nebo-3) | Ezra 10:43 | unknown, no pin: Nuba | KI: unklar. „Söhne Nebos“ kann eine Sippe sein; der Datensatz selbst wertet „Person, kein Ort“ (695) höher als Nuba (238). |
| [x] | 17 | Beersheba (H0884) | [Beersheba 1](https://www.openbible.info/geo/ancient/ad2f6c2/beersheba-1) | Nehemiah 11:30 | Tel Beer Sheva; point; [31.245, 34.841](https://www.openstreetmap.org/?mlat=31.245&mlon=34.841#map=10/31.245/34.841) | KI: ok |
| [x] | 18 | Migron (H4051) | [Migron 2](https://www.openbible.info/geo/ancient/ade6a96/migron-2) | Isaiah 10:28 | disputed, no pin: Tell Maryam / between Aiath and Michmash / Tell el Askar | KI: ok |
| [x] | 19 | Bethsaida (G0966) | [Bethsaida 1](https://www.openbible.info/geo/ancient/a91b732/bethsaida-1) | Matthew 11:21 | disputed, no pin: At Tell / Al Araj / El Mess’adiyye | KI: ok |
| [x] | 20 | Galilee (H1551) | [Galilee 1](https://www.openbible.info/geo/ancient/a9cf1e8/galilee-1) | John 21:2 | Galilee; region; [32.76, 35.527](https://www.openstreetmap.org/?mlat=32.76&mlon=35.527#map=10/32.76/35.527) | KI: ok |

## B. Names differ by a number or "Mount"

| OK | # | STEP name | Dataset name | Verse | Position | Remark |
|---|---|---|---|---|---|---|
| [x] | 21 | Rehoboth (H7344G) | [Rehoboth 1](https://www.openbible.info/geo/ancient/ab1d954/rehoboth-1) | Genesis 26:22 | Ruheibeh; point; [31.031, 34.566](https://www.openstreetmap.org/?mlat=31.031&mlon=34.566#map=10/31.031/34.566) | KI: ok |
| [x] | 22 | Succoth (H5523H) | [Succoth 2](https://www.openbible.info/geo/ancient/aa28709/succoth-2) | Exodus 13:20 | disputed, no pin: Tell el Maskhuta / Jabal Maryam / Tell er Retaba | KI: ok |
| [x] | 23 | Sinai (H5514G) | [Mount Sinai](https://www.openbible.info/geo/ancient/abfba2a/mount-sinai) | Exodus 34:32 | disputed, no pin: Jebel Musa / Har Karkom / Jebel Sin Bishar | KI: ok |
| [x] | 24 | Hor_Mount (H2023G) | [Mount Hor 1](https://www.openbible.info/geo/ancient/ad8027f/mount-hor-1) | Numbers 20:23 | disputed, no pin: Har Zin / Imaret el Khureisheh / Jebel es Sabha | KI: ok |
| [x] | 25 | Jarmuth (H3412G) | [Jarmuth 1](https://www.openbible.info/geo/ancient/a539e01/jarmuth-1) | Joshua 10:23 | Tel Yarmuth; point; [31.708, 34.975](https://www.openstreetmap.org/?mlat=31.708&mlon=34.975#map=10/31.708/34.975) | KI: ok |
| [x] | 26 | Libnah (H3841H) | [Libnah 1](https://www.openbible.info/geo/ancient/a97b595/libnah-1) | Joshua 10:31 | disputed, no pin: Tell Bornat / Tel Goded / Tel el Beida | KI: ok |
| [x] | 27 | Debir (H1688G) | [Debir 2](https://www.openbible.info/geo/ancient/ad334c4/debir-2) | Joshua 15:7 | disputed, no pin: Khan el Hatrur / Thoghret ed Debr / Khirbet Rabud | KI: ok. Kandidat Khirbet Rabud passt nicht: liegt südlich von Hebron, nicht an der Grenze bei Adummim. |
| [x] | 28 | Seir_Mount (H8165H) | [Mount Seir 2](https://www.openbible.info/geo/ancient/a36c283/mount-seir-2) | Joshua 15:10 | disputed, no pin: Shoresh | KI: ok |
| [x] | 29 | Eder (H5740B) | [Eder 2](https://www.openbible.info/geo/ancient/a1b30e1/eder-2) | Joshua 15:21 | disputed, no pin: Tel Arad / Horbat Adar | KI: ok. Kandidat Horbat Adar liegt weit im Westen, der Vers nennt die Grenze Edoms. |
| [x] | 30 | Zanoah (H2182H) | [Zanoah 2](https://www.openbible.info/geo/ancient/afe28fe/zanoah-2) | Joshua 15:56 | disputed, no pin: Khirbet Beit Amra / Khirbet Umm el Amad / Khirbet Bism | KI: ok. Verse und Lage passen zum Bergland; die Kommentare zu Zanoah 1 und 2 sind im Datensatz vertauscht. |
| [x] | 31 | Bethlehem (H1035H) | [Bethlehem 2](https://www.openbible.info/geo/ancient/a308715/bethlehem-2) | Joshua 19:15 | Beit Lahm; point; [32.735, 35.186](https://www.openstreetmap.org/?mlat=32.735&mlon=35.186#map=10/32.735/35.186) | KI: ok |
| [x] | 32 | Beth-shemesh (H1053I) | [Beth-shemesh 3](https://www.openbible.info/geo/ancient/a85cbab/beth-shemesh-3) | Judges 1:33 | Tel Rosh; point; [33.041, 35.333](https://www.openstreetmap.org/?mlat=33.041&mlon=35.333#map=10/33.041/35.333) | KI: ok |
| [x] | 33 | Moreh (H4176H) | [Moreh 2](https://www.openbible.info/geo/ancient/a772880/moreh-2) | Judges 7:1 | Givat HaMoreh; point; [32.618, 35.349](https://www.openstreetmap.org/?mlat=32.618&mlon=35.349#map=10/32.618/35.349) | KI: ok |
| [x] | 34 | Etam (H5862H) | [Etam 2](https://www.openbible.info/geo/ancient/a47f86c/etam-2) | 1 Chronicles 4:32 | disputed, no pin: Khirbet el Khokh / Tell Eton | KI: ok. Lage zweifelhaft: erster Kandidat Khirbet el Khokh liegt bei Bethlehem, der Vers nennt Orte Simeons im Süden; Tell Eton passt besser. |
| [x] | 35 | Most_Holy_Place (H6944H) | [Most Holy Place 2](https://www.openbible.info/geo/ancient/a9acaaf/most-holy-place-2) | 2 Chronicles 5:7 | Mount Moriah; point; [31.778, 35.236](https://www.openstreetmap.org/?mlat=31.778&mlon=35.236#map=10/31.778/35.236) | KI: ok |
| [x] | 36 | Zanoah (H2182G) | [Zanoah 1](https://www.openbible.info/geo/ancient/a28f432/zanoah-1) | Nehemiah 3:13 | Khirbet Zanu; point; [31.719, 35.001](https://www.openstreetmap.org/?mlat=31.719&mlon=35.001#map=10/31.719/35.001) | KI: ok |
| [x] | 37 | Tabor_Mount (H8396G) | [Mount Tabor](https://www.openbible.info/geo/ancient/acd63ee/mount-tabor) | Psalms 89:12 (reader: 89:13) | Jebel et Tur; point; [32.686, 35.393](https://www.openstreetmap.org/?mlat=32.686&mlon=35.393#map=10/32.686/35.393) | KI: ok |
| [x] | 38 | Bethany (G0963G) | [Bethany 1](https://www.openbible.info/geo/ancient/a4f35bc/bethany-1) | Luke 24:50 | Al Eizariya; point; [31.772, 35.256](https://www.openstreetmap.org/?mlat=31.772&mlon=35.256#map=10/31.772/35.256) | KI: ok |
| [x] | 39 | Antioch (G0490G) | [Antioch 1](https://www.openbible.info/geo/ancient/ae41ab4/antioch-1) | Acts 14:26 | Antioch on the Orontes; point; [36.227, 36.172](https://www.openstreetmap.org/?mlat=36.227&mlon=36.172#map=10/36.227/36.172) | KI: ok |
| [x] | 40 | Antioch (G0490H) | [Antioch 2](https://www.openbible.info/geo/ancient/a6c704a/antioch-2) | 2 Timothy 3:11 | Antioch in Pisidia; point; [38.306, 31.189](https://www.openstreetmap.org/?mlat=38.306&mlon=31.189#map=10/38.306/31.189) | KI: ok |

## C. Random matches

| OK | # | STEP name | Dataset name | Verse | Position | Remark |
|---|---|---|---|---|---|---|
| [x] | 41 | Goshen (H1657G) | [Goshen 1](https://www.openbible.info/geo/ancient/a60f092/goshen-1) | Genesis 46:29 | Qantir; region; [30.799, 31.834](https://www.openstreetmap.org/?mlat=30.799&mlon=31.834#map=10/30.799/31.834) | KI: ok |
| [x] | 42 | Seir (H8165A) | [Mount Seir 1](https://www.openbible.info/geo/ancient/ae981db/mount-seir-1) | Deuteronomy 2:12 | Jebel esh Shera; region; [30.184, 35.317](https://www.openstreetmap.org/?mlat=30.184&mlon=35.317#map=10/30.184/35.317) | KI: ok |
| [x] | 43 | Bethel (H1008G) | [Bethel 1](https://www.openbible.info/geo/ancient/a64f355/bethel-1) | Joshua 8:12 | Beitin; point; [31.923, 35.241](https://www.openstreetmap.org/?mlat=31.923&mlon=35.241#map=10/31.923/35.241) | KI: ok |
| [x] | 44 | Lebanon_Valley (H3844I) | [Valley of Lebanon](https://www.openbible.info/geo/ancient/ac2192b/valley-of-lebanon) | Joshua 11:17 | Beqaa Valley; region; [34.009, 36.145](https://www.openstreetmap.org/?mlat=34.009&mlon=36.145#map=10/34.009/36.145) | KI: ok. Punkt steht für die ganze Bekaa; Baal-Gad am Hermon liegt an ihrem Südende. |
| [x] | 45 | Hormah (H2767) | [Hormah](https://www.openbible.info/geo/ancient/ada25df/hormah) | Joshua 12:14 | disputed, no pin: Tel Masos / Tel Halif / Tel Malhata | KI: ok |
| [x] | 46 | Gibeah (H1390H) | [Gibeah 1](https://www.openbible.info/geo/ancient/ac24f5f/gibeah-1) | Judges 20:30 | Tel el Ful; point; [31.823, 35.231](https://www.openstreetmap.org/?mlat=31.823&mlon=35.231#map=10/31.823/35.231) | KI: ok |
| [x] | 47 | Egypt (H4714G) | [Egypt](https://www.openbible.info/geo/ancient/af301ca/egypt) | 1 Samuel 2:27 | Ain Shams; region; [30.129, 31.308](https://www.openstreetmap.org/?mlat=30.129&mlon=31.308#map=10/30.129/31.308) | KI: ok |
| [x] | 48 | Shaaraim (H8189G) | [Shaaraim 1](https://www.openbible.info/geo/ancient/a28da66/shaaraim-1) | 1 Samuel 17:52 | disputed, no pin: Khirbet es Sira / Tall al Ajjul / Khirbet Qeiyafa | KI: ok. Kandidat Tall al Ajjul (bei Gaza) passt nicht zur Flucht nach Gath und Ekron; er gehört zu Shaaraim 2. |
| [x] | 49 | Hachilah (H2444) | [Hachilah](https://www.openbible.info/geo/ancient/a28a7df/hachilah) | 1 Samuel 26:1 | disputed, no pin: Zahrat al Kula | KI: ok |
| [x] | 50 | Abel-meholah (H0065) | [Abel-meholah](https://www.openbible.info/geo/ancient/a5a1bdd/abel-meholah) | 1 Kings 4:12 | Tell Abu Sus; point; [32.374, 35.561](https://www.openstreetmap.org/?mlat=32.374&mlon=35.561#map=10/32.374/35.561) | KI: ok |
| [x] | 51 | Beth-gader (H1013) | [Beth-gader](https://www.openbible.info/geo/ancient/a571072/beth-gader) | 1 Chronicles 2:51 | disputed, no pin: Khirbet Jedur / Bethlehem / Valley of Elah | KI: ok |
| [x] | 52 | Golan (H1474) | [Golan](https://www.openbible.info/geo/ancient/abb5c1e/golan) | 1 Chronicles 6:71 (reader: 6:56) | Saham al Jawlan; point; [32.781, 35.935](https://www.openstreetmap.org/?mlat=32.781&mlon=35.935#map=10/32.781/35.935) | KI: ok |
| [x] | 53 | Ammon (H5983) | [Ammon](https://www.openbible.info/geo/ancient/a6046fa/ammon) | 1 Chronicles 19:9 | Amman; region; [31.955, 35.934](https://www.openstreetmap.org/?mlat=31.955&mlon=35.934#map=10/31.955/35.934) | KI: ok. Der Vers meint das Volk („Kinder Ammon“), nicht das Gebiet. |
| [x] | 54 | Lachish (H3923) | [Lachish](https://www.openbible.info/geo/ancient/a3cc590/lachish) | 2 Chronicles 11:9 | Tell ed Duweir; point; [31.565, 34.849](https://www.openstreetmap.org/?mlat=31.565&mlon=34.849#map=10/31.565/34.849) | KI: ok |
| [x] | 55 | Jerusalem (H3389) | [Jerusalem](https://www.openbible.info/geo/ancient/a15257a/jerusalem) | 2 Chronicles 30:2 | Jerusalem; point; [31.777, 35.234](https://www.openstreetmap.org/?mlat=31.777&mlon=35.234#map=10/31.777/35.234) | KI: ok |
| [x] | 56 | Fish_Gate (H1709G) | [Fish Gate](https://www.openbible.info/geo/ancient/a6057f5/fish-gate) | Nehemiah 3:3 | Jerusalem; settlement; [31.777, 35.234](https://www.openstreetmap.org/?mlat=31.777&mlon=35.234#map=10/31.777/35.234) | KI: ok |
| [x] | 57 | East_Gate (H4217G) | [East Gate](https://www.openbible.info/geo/ancient/a4e8401/east-gate) | Nehemiah 3:29 | Jerusalem; settlement; [31.777, 35.234](https://www.openstreetmap.org/?mlat=31.777&mlon=35.234#map=10/31.777/35.234) | KI: ok |
| [x] | 58 | Edom (H0123G) | [Edom](https://www.openbible.info/geo/ancient/a2735ff/edom) | Ezekiel 32:29 | Buseira; region; [30.746, 35.604](https://www.openstreetmap.org/?mlat=30.746&mlon=35.604#map=10/30.746/35.604) | KI: ok. Der Vers meint das Volk und seine Könige. |
| [x] | 59 | Gabbatha (G1042) | [Gabbatha](https://www.openbible.info/geo/ancient/aec23b1/gabbatha) | John 19:13 | Herod’s palace in Jerusalem; center, radius 500 m; [31.776, 35.228](https://www.openstreetmap.org/?mlat=31.776&mlon=35.228#map=10/31.776/35.228) | KI: ok |
| [x] | 60 | Laodicea (G2993) | [Laodicea](https://www.openbible.info/geo/ancient/a83fb1e/laodicea) | Colossians 4:16 | Laodicea on the Lycus; point; [37.836, 29.108](https://www.openstreetmap.org/?mlat=37.836&mlon=29.108#map=10/37.836/29.108) | KI: ok |
