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

Begynd med fiktive gæster. Hver gyldig ændring gemmes automatisk i `App_Data`. Brug en ny bordplan til at afprøve funktionerne, hvis du allerede har en rigtig bordplan.

| Afprøv | Det skal du se |
| --- | --- |
| Åbn appen, og opret et rundt bord med 8 stole, et firkantet med 6 og et rektangulært med 10. Prøv også at angive 21 stole. | Du kan indtaste et valgfrit bordnavn. Et tomt navnefelt giver automatisk et bordnummer. Stolene vises i det valgte antal. Ugyldige indtastninger giver en fejl. |
| Tilføj **Anna Jensen** som kvinde og **Jens Hansen** som mand. Tilføj også en anden gæst ved navn **Anna Jensen**. | Anna har et rødt ikon, og Jens har et grønt. De to gæster med samme navn kan placeres hver for sig. Vælg køn for alle nye gæster. Køn kan ændres fra gæstens blyant. |
| Træk Anna fra listen til stol 8. Træk Jens til samme stol og derpå til gulvet. Prøv også at slippe ham midt på bordet og på en ledig stol. | Anna bliver på stol 8. Jens beholder sin status ved ugyldige træk og vises på stolen efter et gyldigt træk. |
| Flyt en gæst fra stol til stol ved samme bord og mellem to borde. Slip en placeret gæst i området **Ikke placeret**. | Gæsten vises kun én gang. Den gamle stol bliver ledig, og status og statistik opdateres. Du kan også vælge en gæst fra listen og klikke på en stol. |
| Træk Anna fra én stol til en anden. | Gæsten flytter sig, og begge stole bliver stående ved bordet. Klik på Anna i gæstelisten og derefter på en ledig stol, eller klik på Anna på stolen for at åbne gæstens redigering. Brug **Flyt til Ikke placeret** i redigeringen for at frigive pladsen. |
| Tag fat i kanten af bordet, og træk langs kanten rundt om bordets midte. | Bordet drejer frit, og håndtaget griber kort ved 0°/360°, 90°, 180° og 270°. Gæster og stole følger med. Med fokus på en sidemarkering kan du også bruge **Shift+venstre/højre piletast**. |
| Vælg et bord, klik på **Kopiér bord**, og klik på gulvet. Prøv også at annullere med **Esc**. | Kopien har samme form, vinkel, antal stole og stoleplaceringer. Alle stole ved kopien er ledige. |
| Træk et bord med en gæst til kanten. Vælg bordet og **Rediger bord** for at ændre form eller antal stole. | Borde og stole bliver i lokalet. Hvis en stol skal fjernes, skal du først frigive pladsen. Brug de små prikker og streger ved bordkanten til at ændre størrelsen. Stolene følger bordet. |
| Markér et bord med en gæst på planen, og tryk **Backspace** eller vælg **Slet bord**. Prøv både **Annuller** og **Slet bord**. Slet derefter en anden placeret gæst fra gæstelisten. | Annullering bevarer data. Gæsten ved det slettede bord placeres tilbage på listen. Gæstens egen sletteknap fjerner gæsten og frigiver stolen. |
| Zoom ind, flyt et bord eller en gæst, og klik på procenttallet. Vælg også **Byt pladser** med to placerede gæster. | Zoom skalerer hele planen uden at ændre koordinaterne. Ved et bytte uden konflikt bytter gæsterne præcis de to valgte stole. |
| Åbn **Tilføj bord**, og klik på **Tilføj buffetbord uden stole**. | Planen får et rektangulært bord mærket **Buffet** med stegt kød, kartofler, salat, brød, dressinger og tallerkener. Det kan flyttes, drejes, kopieres og ændres i størrelse med samme håndtag som dansegulvet. Det tæller med i grænsen på 20 borde. |
| Vælg **Tilføj bord → Tilføj bar uden stole**, og gør baren større. Drej den ved at trække langs en side. | Halvmånebaren vises med vin- og whiskyflasker samt glas og har en plads til en bartender bag disken. Den kan flyttes, skaleres og drejes som buffetbordet. |
| Markér **Bartender**, når du opretter eller redigerer en gæst. Træk derefter gæsten til pladsen inde i halvmånebaren. | Der kan stå én bartender ved hver bar. Bartenderpladsen tæller som en placering, men bruger ingen stol. Når du sletter baren eller fjerner rollen, flyttes gæsten tilbage til **Ikke placeret**. |
| Gør et spisebord eller buffetbord større, og træk størrelseshåndtaget tilbage mod startstørrelsen. Prøv også **Startstørrelse** på et markeret bord. | Håndtaget griber let tæt på startstørrelsen, og knappen gendanner den direkte. |
| Ændr antallet af stole på et bord, og drej derefter bordet. | Der er en tallerken, kniv og gaffel ud for hver stol. Opdækningen følger med, når bordet drejes eller ændrer størrelse. |
| Opret et rektangulært bord med seks stole og et med otte. Tilføj også et firkantet bord med standardantallet. | Bordet med seks stole har tre stole på hver langside. Ved otte er der også én ved hver bordende. Det firkantede bord har to stole på hver af to modstående sider. |
| Placér alle gæster. Stop appen med **Ctrl+C**, start den igen, og åbn bordplanen. | Status bliver automatisk **Bordplanen er færdig**. Bordplanen og buffetbordene vises som før genstart. |
| Ændr bordets størrelse med en lille prik eller streg langs bordkanten. Drej derefter bordet. | Prikkerne skalerer begge dimensioner, og stregerne ændrer én ad gangen. Stolene følger bordet og beholder deres gæster. |
| Vælg **Brud** eller **Gom** under **Rediger gæst**, og placér gæsten. Placér også to gæster med samme navn. | Bruden er lyserød med tiara, gommen er blå med krone, og gæster med samme navn har hvert sit gæstenummer ved stolen og i listen. **Gæstenavne** slår navnevisningen på planen til og fra. |
| Find **Indgang** midt på lokalets nederste kant. Brug **Tilføj dansegulv** ved siden af **Tilføj bord**. Flyt gulvet og tilpas det med håndtagene. Brug det runde drejehåndtag eller **Drej 5°** for at dreje gulvet. Tilføj et gulv mere, markér ét, og bekræft sletningen via **Slet dansegulv** eller **Backspace**. | Hjørnerne skalerer proportionalt, og sidehåndtagene justerer én dimension ad gangen. Dansegulv og buffet griber ved 90°, 180°, 270° og 360°. Det slettede gulv fjernes, og de øvrige gulves placering, størrelse og vinkel bevares efter genstart. |
| Opret en gæst, og åbn **Rediger gæst** for at tilføje flere **Særlige behov**. Vælg et eksisterende behov for en anden gæst. Placér dem ved samme bord, og vælg bordet. | Gæstelisten og stolene markerer gæster med særlige behov. Vælg en placeret gæst for at se behovene. Bordets oversigt viser antallet for hvert behov og følger med, når gæster flyttes eller redigeres. |
| Vælg **Ikke placeret** eller **Placeret** ved søgefeltet i gæstelisten. | Listen viser den valgte gruppe. Vælg **Alle** for at vise begge grupper igen. |
| Åbn **Rediger gæst** og derefter **Gæstekonflikter**. Sæt flueben ved de relevante gæster. Forsøg at placere en af dem ved det bord, der giver en konflikt. | Konflikten vises for begge gæster. En afvist placering vises i en dialog. Hvis gæsten allerede sidder ved et bord, bevares pladsen ved en konflikt. En gæst uden plads bliver i **Ikke placeret**. **OK** lukker beskeden. Ved et bytte med konflikt beholder begge gæster deres pladser, og dialogen viser årsagen. |
| Forsøg at placere en ikke-placeret gæst, når de andre borde er fulde eller blokeret af konflikter. Afprøv begge valg i dialogen. | Dialogen viser de involverede gæster og forklarer, hvorfor der mangler en plads. **OK** lukker dialogen og lader gæsten stå under **Ikke placeret**. **Opret bord og placér gæst** opretter et rektangulært bord med seks pladser, hvis der stadig mangler en plads. |
| Opret et **ovalt** bord, og træk, drej og tilpas bordet. | Stolene og opdækningen følger den ovale kant. Bordet kan redigeres, kopieres og slettes som de øvrige spiseborde. |
| Opret en **Ny bordplan**, og brug derefter **Omdøb bordplan** og **Kopiér bordplan** under **Handlinger** øverst til højre. Skift mellem planerne. | Hver plan har sine egne gæster, borde og dekorationer. En kopi bevarer indholdet og kan redigeres uafhængigt. **Slet bordplan** kræver bekræftelse. Sletning af den sidste plan viser en tom oversigt. |
| Vælg **Handlinger** og derefter **Nulstil** på en prøveplan. Prøv først at annullere, og gentag derefter med bekræftelse. | Bordplanen tømmes først ved bekræftelse. Buffetborde og dansegulve slettes sammen med resten af planens indhold. |

## Rammer for versionen

Appen kan gemme flere selvstændige bordplaner pr. appmappe og er beregnet til én bruger på en computer med mus og tastatur. Der kan oprettes op til 20 borde. Spiseborde har 1–20 stole. Buffetborde og barer har ingen stole. Borde kan overlappe. Når du reducerer antallet af stole, fjernes stolene med de højeste numre først. Ved ændring af bordform eller rotation flytter appen kun bordet, hvis det er nødvendigt for at holde det helt inden for lokalet.

Standardborde og stole er gjort lidt større, og gæstenavnene på planen har større skrift. Tidligere justerede bordmål bevares.

Når opdateringen åbner en eksisterende database, opgraderes den automatisk. Den oprindelige database registreres som **Bordplan**. Nye bordplaner starter uden dansegulv. Eksisterende planer beholder deres dansegulv, også hvis det hidtil blev vist med standardmål. Sikkerhedskopiér hele mappen `App_Data` for at bevare oversigten og alle bordplaner. Stole, der tidligere blev flyttet manuelt, vises igen på deres faste pladser ved bordet. Gæster beholder bord og stolenummer. Retter fra den tidligere buffetside ligger stadig i databasen uden at blive vist på bordplanen. Tidligere bordnavne vises igen. Navne kan redigeres eller ryddes under **Rediger bord**. Eksisterende gæster starter med køn **Ikke angivet** og kan redigeres enkeltvis.

Brugerens afprøvning er sidste trin i kravspecifikationens Definition of Done.
