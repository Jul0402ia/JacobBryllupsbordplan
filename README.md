# Bryllupsbordplan

Indret bryllupslokalet set oppefra, og giv hver gæst en stol. Appen er bygget i C# med ASP.NET Core Blazor Web App (Interactive Server), Entity Framework Core og SQLite. Brugerfladen er på dansk.

## Start på din egen computer

1. Installer **.NET 10 SDK** fra [.NETs downloadside](https://dotnet.microsoft.com/download/dotnet/10.0). Vælg SDK til dit styresystem.
2. På [GitHub](https://github.com/Jul0402ia/JacobBryllupsbordplan) kan du vælge **Code → Download ZIP** og pakke mappen ud. Hvis du bruger Git, kan du i stedet køre `git clone https://github.com/Jul0402ia/JacobBryllupsbordplan.git`.
3. Åbn en terminal i den udpakkede mappe med filen `JacobBryllupsbordplan.csproj`. Skriv følgende, og tryk Enter.

   ```sh
   dotnet run
   ```

4. Åbn [http://localhost:3000](http://localhost:3000) i en moderne browser. Lad terminalen være åben, mens du arbejder. Første opstart henter projektets pakker fra internettet.
5. Når du er færdig, kan du stoppe appen med **Ctrl+C** i terminalen. Brug samme mappe og samme kommando næste gang.

Hvis port 3000 er optaget, kan du køre `dotnet run -- --urls http://localhost:3001` og åbne [http://localhost:3001](http://localhost:3001).

## Prøv funktionerne

Begynd med fiktive gæster. Hver gyldig ændring gemmes automatisk i `App_Data/bordplan.db`. Brug eventuelt en kopi af appmappen til afprøvning, hvis du allerede har en rigtig bordplan.

| Afprøv | Det skal du se |
| --- | --- |
| Åbn appen, og opret et rundt bord med 8 stole, et firkantet med 6 og et rektangulært med 10. Prøv også at angive 21 stole. | Bordene får automatisk et nummer, og stolene vises i det valgte antal. Ugyldige indtastninger giver en fejl. |
| Tilføj **Anna Jensen** som kvinde og **Jens Hansen** som mand. Prøv derefter `  anna   jensen  `. | Anna har et rødt ikon, og Jens har et grønt. Dubletten afvises. Køn kan ændres fra gæstens blyant. |
| Træk Anna fra listen til stol 8. Træk Jens til samme stol og derpå til gulvet. Prøv også at slippe ham midt på bordet og på en ledig stol. | Anna bliver på stol 8. Jens beholder sin status ved ugyldige træk og vises på stolen efter et gyldigt træk. |
| Flyt en gæst fra stol til stol ved samme bord og mellem to borde. Slip en placeret gæst i området **Ikke placeret**. | Gæsten vises kun én gang. Den gamle stol bliver ledig, og status og statistik opdateres. Du kan også vælge en gæst fra listen og klikke på en stol. |
| Klik på bordet, vælg **Flyt stole**, og træk stol 8 til en ny position omkring bordet. | Stolens position ændres, og Anna følger med. Slå **Flyt stole** fra for igen at trække en gæst mellem stole. |
| Klik på et bord, og hold museknappen nede på det lilla drejehåndtag. Før musen rundt om bordets midte. | Bordet drejer frit, og håndtaget griber kort ved 0°/360°, 90°, 180° og 270°. Gæster og stole følger med. Med fokus på håndtaget kan du også bruge venstre og højre piletast. |
| Vælg et bord, klik på **Kopiér bord**, og klik på gulvet. Prøv også at annullere med **Esc**. | Kopien har samme form, vinkel, antal stole og stoleplaceringer. Alle stole ved kopien er ledige. |
| Træk et bord med en gæst til kanten. Vælg bordet og **Rediger bord** for at ændre form eller antal stole. | Borde og stole bliver i lokalet. Hvis en stol skal fjernes, skal du først frigive pladsen. Brug **Nulstil stole** for at gendanne standardplaceringerne ved det valgte bord. |
| Slet et bord med en gæst. Prøv både **Annuller** og **Slet bord**. Slet derefter en anden placeret gæst fra gæstelisten. | Annullering bevarer data. Gæsten ved det slettede bord placeres tilbage på listen. Gæstens egen sletteknap fjerner gæsten og frigiver stolen. |
| Zoom ind, flyt et bord eller en gæst, og klik på procenttallet. Vælg også **Byt pladser** med to placerede gæster. | Zoom skalerer hele planen uden at ændre koordinaterne. Ved ombytning bytter gæsterne præcis de to valgte stole. |
| Åbn **Buffet** øverst. Tilføj f.eks. Kartoffelsalat som tilbehør og Mousse som dessert, og træk retterne på plads. Vælg **Fremvis buffet**. | Retterne vises i deres valgte positioner med navn og ikon. Fremvisningen skjuler redigeringsfelterne. Klik på **Afslut fremvisning** for at vende tilbage til redigeringen. |
| Placér alle gæster. Stop appen med **Ctrl+C**, start den igen, og åbn begge moduler. | Status bliver automatisk **Bordplanen er færdig**. Både bordplanen og buffeten vises som før genstart. |
| Vælg **Nulstil** på en prøveplan. Prøv først at annullere, og gentag derefter med bekræftelse. | Bordplanen tømmes først ved bekræftelse. Buffeten gemmes særskilt og kan fortsat åbnes. |

## Rammer for versionen

Appen gemmer én bordplan og én buffet pr. appmappe og er beregnet til én bruger på en computer med mus og tastatur. Der kan oprettes 20 borde med 1–20 stole hver. Borde kan overlappe. Når du reducerer antallet af stole, fjernes stolene med de højeste numre først. Ved ændring af bordform eller rotation flytter appen kun bordet, hvis det er nødvendigt for at holde det helt inden for lokalet.

Når opdateringen åbner en eksisterende database, tilføjes de nye felter automatisk. Tidligere bordnavne gemmes stadig i databasen. Opdateringen viser bordnumre i brugerfladen. Eksisterende gæster starter med køn **Ikke angivet** og kan redigeres enkeltvis.

Brugerens afprøvning er sidste trin i kravspecifikationens Definition of Done.
