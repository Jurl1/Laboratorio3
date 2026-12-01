# Laboratorio 3: plan de implementación, parte 3

**Proyecto:** Lab3, reviews de películas, series y animes
**Autor:** Santiago Juri Nam
**Base:** [`PLAN.md`](PLAN.md) (fases 0 a 8) y [`PLAN-2.md`](PLAN-2.md) (fases 9 a 18). Este plan suma las fases 19 a 22.
**Estado:** fases 19 a 22 con código y tests (176 en verde). Falta cargar `Gemini__ApiKey` y la prueba con fotos reales del paso 0 de la fase 22.

---

## 1. Objetivo

Tres funciones nuevas:

1. **Favoritear títulos:** películas, series y anime.
2. **Favoritear actores.**
3. **Buscar un actor por foto**, usando IA (API de Gemini).

Y una consecuencia de las dos primeras: **lo que favoriteás genera novedades en `/actividad`**. Por ejemplo, una secuela anunciada de una película favorita, o una película nueva de un actor favorito.

Las reglas de [`CLAUDE.md`](CLAUDE.md) no cambian. Las que más pesan acá:

- **TMDB sigue siendo la única fuente del catálogo.** Gemini **no** es una fuente de datos: solo sugiere un nombre a partir de una foto, y ese nombre siempre se busca y se confirma en TMDB. Lo que se muestra (foto, filmografía, IDs) sale de TMDB.
- **La API key de Gemini queda solo en el servidor** (`deploy/.env`), igual que la de TMDB y la de YouTube.
- Todo lo que viene de APIs externas se cachea en `ApiCache`.
- Anti-forgery en todos los POST. Nada de HTML de usuario.
- **SQL portable:** las tablas nuevas tienen que andar en SQLite (tests) y MySQL (CI y producción). Nada de índices filtrados.

---

## 2. Qué hay hoy y qué se reusa

| Pieza existente | Para qué sirve acá |
|---|---|
| `Titles` + `CatalogService.EnsureTitleAsync` | Crear la fila del título al favoritearlo, igual que hoy con watchlist y reviews. |
| `TmdbItem.BelongsToCollection` (detalle) y `GET /collection/{id}` (fase 13) | Saber a qué saga pertenece una película y qué otras partes tiene. **Así se detectan secuelas.** |
| `GET /person/{id}?append_to_response=combined_credits` (fase 12) | Filmografía completa de un actor, con fecha de estreno de cada película. **Así se detectan películas nuevas.** |
| `ApiCache` | Cachear las respuestas de TMDB y de Gemini. |
| `SocialController.Feed` (`/actividad`) | Hoy muestra solo reviews de los usuarios que seguís. Se amplía para mostrar también las novedades de tus favoritos. |
| `CacheCleanup` / `ImdbImportWorker` | Modelo para el proceso en segundo plano que revisa los favoritos una vez por día. |
| `Avatars.Detect` (fase 16) | Validar el contenido real de la foto subida (JPG, PNG o WebP). |
| `YouTubeClient` + `YouTubeOptions` | Modelo para `GeminiClient` + `GeminiOptions`: `HttpClient` tipado, key por variable de entorno, excepción propia cuando el servicio no está disponible. |
| Rate limiter (`RateLimits.Social`, `RateLimits.Auth`) | Sumar una política para la búsqueda por foto. |

**Hoy las personas no se guardan en la base:** solo se cachean (decisión de la fase 12). Para favoritear actores hace falta una tabla `People`, así la relación usuario ↔ actor tiene FK real.

---

## 3. Fases

Esfuerzo estimado: **S** = medio día · **M** = 1 a 2 días · **L** = 3 días o más.

| # | Fase | Esfuerzo | Depende de |
|---|---|---|---|
| 19 | Favoritos: películas, series y anime | S | — |
| 20 | Favoritos: actores (tabla `People`) | M | — |
| 21 | Novedades de favoritos en la actividad | L | 19 y 20 |
| 22 | Buscar actor por foto con Gemini | M | 20 (para favoritear el resultado) |

Cada fase se cierra igual que antes: compila, pasan los tests (SQLite y MySQL en el CI), se actualiza el estado en `CLAUDE.md` y se propone el commit.

---

### Fase 19: favoritear películas, series y anime (S)

**Resultado verificable:** en la ficha de cualquier título (película, serie o anime) aparece un corazón. Al tocarlo queda marcado, el título aparece en `/usuario/{u}/favoritos`, y al tocarlo de nuevo se quita.

**Modelo:**

```
FavoriteTitles   UserId (FK → AspNetUsers), TitleId (FK → Titles), CreatedAt
                 PK (UserId, TitleId)        índice (TitleId)
Titles           + CollectionId (int, null)   + CollectionName (null)
```

- La PK compuesta impide favoritear dos veces la misma película.
- Las dos FK son en cascada: si se borra el usuario o el título, se borra el favorito.
- Es una sola tabla para los tres tipos: el tipo ya está en `Titles.TmdbType` y el anime se reconoce por `Titles.IsAnime`.
- `Titles.CollectionId` y `CollectionName` se llenan en `SyncTitleAsync` desde `belongs_to_collection`, que ya viene en el detalle cacheado. Hacen falta en la fase 21 para buscar secuelas sin pedirle a TMDB el detalle de cada favorito. En TMDB solo las películas tienen saga, así que en series y anime quedan en NULL.

**Backend:**

- `FavoritesController`:
  - `POST /favoritos/titulo/{tipo}/{id}`: alterna el favorito y responde JSON (`{ favorito: true }`) para el `fetch`. Sin JS, redirige a la ficha.
  - `{tipo}` es `pelicula` o `serie`, como en el resto de las rutas. El anime entra como serie o película según TMDB.
  - `[Authorize]`, anti-forgery y `RateLimits.Social`.
  - Usa `EnsureTitleAsync`, así el título queda en `Titles` aunque nadie lo haya puntuado.
- Límite: **200 favoritos por usuario**. Acota el trabajo de la fase 21 y evita abuso.

**Vistas:**

- Corazón en la ficha (`Titles/Detail`) de películas, series y anime, al lado de los botones de watchlist.
- `/usuario/{u}/favoritos`: **pública**, como las listas. Grilla de pósters con pestañas **Películas · Series · Anime** (la de actores llega en la fase 20).
- Link "Favoritos" en el perfil.

**Otros:**

- Sumar los favoritos al **exportar mis datos** (fase 16).
- Borrar cuenta: ya lo cubre el cascade.

**Tests:**

- Favoritear y desfavoritear una película, una serie y un anime.
- No duplica.
- Las pestañas separan bien películas, series y anime.
- Otro usuario (y un anónimo) ve los favoritos en el perfil público.
- Anónimo que intenta favoritear → login.
- Sin token anti-forgery → 400.
- Límite de 200.
- `CollectionId` se guarda al sincronizar.
- Borrar el usuario borra sus favoritos.

---

### Fase 20: favoritear actores (M)

**Resultado verificable:** en `/persona/{id}` hay un corazón. El actor aparece en la pestaña "Actores" de `/usuario/{u}/favoritos`, con su foto.

**Modelo:**

```
People           Id (PK), TmdbId (único), Name, ProfilePath (null), KnownForDepartment (null), LastSyncedAt
FavoritePeople   UserId (FK → AspNetUsers), PersonId (FK → People), CreatedAt
                 PK (UserId, PersonId)        índice (PersonId)
```

- `People` es la contraparte de `Titles`: guarda **solo lo mínimo** para listar y relacionar. Biografía y filmografía siguen saliendo del caché de TMDB, como hoy.
- `EnsurePersonAsync(tmdbId)` en `CatalogService`, igual que `EnsureTitleAsync`: crea o actualiza la fila (cada 7 días) desde el detalle de persona ya cacheado.

**Backend:**

- `POST /favoritos/persona/{id}`: mismo patrón que la fase 19 (toggle, JSON, anti-forgery, rate limit, límite de 200).

**Vistas:**

- Corazón en `Views/People/Person.cshtml`.
- Pestaña "Actores" en `/usuario/{u}/favoritos`.

**Tests:**

- Favoritear crea la fila en `People` una sola vez, aunque lo favoriteen dos usuarios.
- Toggle.
- Cascade al borrar usuario.
- Persona inexistente en TMDB → 404.

---

### Fase 21: novedades de favoritos en la actividad (L)

**Resultado verificable:** si favoriteás una película de una saga con una entrega anunciada, o un actor con una película por estrenarse, en `/actividad` aparece una tarjeta "Se viene: …" con póster, fecha y el motivo ("de la saga *X*" o "con *Actor*"). Aparece aunque no sigas a nadie.

#### Qué cuenta como novedad

| Origen | Cómo se detecta | Se muestra si |
|---|---|---|
| **Saga** de una película favorita | `GET /collection/{CollectionId}` → `parts` | Es otra parte de la saga y su estreno está **en el futuro, sin fecha (anunciada) o en los últimos 60 días**. |
| **Actor** favorito | `combined_credits.cast` del actor | Es una **película** (`media_type = movie`) con estreno en esa misma ventana, el actor está entre los **primeros 10 del reparto** (`order`), no es documental (género 99) ni aparece como sí mismo ("Self", "Himself"). |

- Los filtros del actor evitan llenar el feed de cameos y documentales. Hay que agregar `Order` a `TmdbItem`, porque hoy no se mapea.
- **Series y anime favoritos no generan novedades en esta fase.** Se pueden favoritear (fase 19), pero TMDB no tiene sagas de series. "Temporada nueva de una serie favorita" sería una fase aparte, con `next_episode_to_air`.
- Por lo mismo, las novedades de actores son solo películas. En `combined_credits`, la fecha de una serie es la de su primer episodio, no la de la aparición del actor, y eso daría avisos falsos.
- Las películas que ya salieron hace más de 60 días no son "novedad". Ya se ven en la ficha (sección "Saga", fase 13) y en la filmografía del actor.

#### Modelo

```
RelatedReleases  Id (PK)
                 TitleId (FK → Titles)            la película nueva
                 Reason (0 = Saga, 1 = Actor)
                 CollectionId (int, null)         si Reason = Saga
                 PersonId (FK → People, null)     si Reason = Actor
                 Character (null)                 papel del actor
                 DetectedAt
                 único (TitleId, CollectionId) · único (TitleId, PersonId) · índice (DetectedAt)
```

- **La tabla es global, no por usuario.** Guarda "la saga X tiene una película nueva Y" y "el actor Z tiene una película nueva Y". El feed de cada usuario se arma cruzando con sus favoritos. Así:
  - no se duplica una fila por cada usuario;
  - si favoriteás un actor hoy, ves enseguida las novedades que ya se habían detectado.
- **Los dos índices únicos con columnas que pueden ser NULL** funcionan igual en MySQL y en SQLite, porque los NULL no chocan entre sí. Por eso cada tipo de novedad queda protegido contra duplicados por su propio índice, sin índices filtrados.
- La película nueva se guarda como fila en `Titles` con los datos que ya vienen en el crédito o en la saga (nombre, póster, fecha) y `LastSyncedAt` vieja. Así se completa sola la primera vez que alguien abre su ficha, sin un pedido extra a TMDB por cada novedad.

#### Cuándo se detecta

1. **Al favoritear** (fases 19 y 20): se revisa en el momento la saga o el actor, usando el caché. Así la novedad aparece enseguida en la actividad. Es la parte que se ve en una demo.
2. **Una vez por día**, con un proceso en segundo plano `FavoritesWatcher` (como `CacheCleanup`):
   - Junta los **distintos** `CollectionId` de las películas favoritas y los **distintos** actores favoritos. Si 50 usuarios favoritean al mismo actor, se le pregunta una sola vez a TMDB.
   - Usa un caché de **24 horas** para estas consultas. Las fichas de persona siguen con 7 días, pero acá importa enterarse rápido de un anuncio.
   - Máximo **4 pedidos por segundo** a TMDB, como el importador de IMDb.
   - Inserta las novedades nuevas e ignora las que ya existen (índices únicos).
   - Si una película cambia de fecha, actualiza `Titles.ReleaseDate`.
   - Loguea cuántas revisó y cuántas encontró.

#### Feed `/actividad`

- Mezcla dos fuentes ordenadas por fecha:
  - **reviews de los usuarios que seguís** (lo de hoy, por `UpdatedAt`);
  - **novedades de tus favoritos** (por `DetectedAt`).
- Filtro arriba: **Todo · Personas que sigo · Mis favoritos**.
- **Paginado:** se piden las primeras `página × 20` de cada fuente, se mezclan en memoria y se corta la página. Alcanza para el volumen de Lab3. Si creciera, se reemplaza por una tabla de eventos.
- **Tarjeta de novedad** (partial `_FeedRelease`):
  - póster;
  - nombre;
  - "Se estrena el 14 may 2027", "Se estrenó hace 3 días" o "Anunciada, sin fecha";
  - motivo: "Nueva entrega de la saga *Matrix*" o "Con *Keanu Reeves* como *Neo*";
  - botón "Agregar a la watchlist".
- **No se muestra** la novedad si es la misma película favorita, ni dos veces la misma película (si entra por la saga y por un actor, se muestra una vez con los dos motivos).
- **Estado vacío:** "Seguí usuarios o favoriteá películas y actores para ver novedades acá."

**Tests** (con `FakeTmdb`, sin red):

- Detección de saga:
  - parte futura → sí;
  - parte vieja → no;
  - sin fecha → sí;
  - la misma película → no.
- Detección de actor:
  - protagonista → sí;
  - `order` 30 → no;
  - documental → no;
  - "Self" → no;
  - serie → no.
- No duplica al correr el worker dos veces.
- Un actor favoriteado por dos usuarios genera un solo pedido a TMDB.
- El feed mezcla reviews y novedades en orden, y los filtros funcionan.
- El feed no muestra novedades de favoritos de otro usuario.
- Probar las migraciones contra MySQL en el CI (job `test-mysql`) por los índices con NULL.

---

### Fase 22: buscar actor por foto con Gemini (M)

**Resultado verificable:**
1. En `/personas/buscar-por-foto` subís una foto de un actor conocido.
2. Lab3 muestra **siempre un resultado**: el actor más probable, más hasta 2 alternativas, cada uno con su foto de TMDB, nivel de confianza y link a su página.
3. Desde ahí lo podés favoritear.
4. Si Gemini no encuentra a nadie pertinente, aparece: **"Gemini no pudo detectar un actor famoso. Probá con otra foto."**

#### Paso 0: prueba de concepto (antes de escribir código)

**Es el riesgo más grande del plan.** Los modelos de Gemini tienen políticas que limitan identificar personas reales por la cara, y pueden negarse aunque sea un actor famoso.

Antes de la fase:
- Probar con `curl` y 10 fotos (actores muy conocidos, menos conocidos, una escena de película, un póster y una persona común).
- Anotar en qué casos responde y en cuáles se niega.

**Decisión tomada:** se va con Gemini igual. Cuando se niegue, el usuario ve "Gemini no pudo detectar un actor famoso. Probá con otra foto." La prueba sirve para:
- saber qué tan seguido va a aparecer ese mensaje;
- ajustar el prompt antes de programar;
- elegir el modelo.

#### Flujo

```
Navegador ──POST foto──► Lab3 ──imagen──► Gemini ──JSON {candidatos}──► Lab3
                                                                         │
                                         TMDB /search/person ◄──nombre───┘
                                                    │
Navegador ◄──candidatos con foto de TMDB────────────┘
```

1. El usuario sube la foto: JPG, PNG o WebP, hasta 4 MB. Se valida el contenido real con `Avatars.Detect`, que se mueve a una clase compartida `ImageSniffer`.
2. Se calcula el SHA-256 de la imagen. **Si ese hash ya está en `ApiCache`** (`gemini:v1:{hash}`, 30 días), se usa la respuesta guardada sin llamar a Gemini.
3. Si no, `GeminiClient` manda la imagen a `generateContent` con:
   - la imagen como `inline_data` en base64;
   - un prompt fijo, **sin texto del usuario**: "La foto muestra a un actor o actriz. Devolvé siempre tu mejor candidato, y hasta 2 alternativas, con nombre y confianza, aunque la confianza sea baja. Usá también el contexto: escena, vestuario, póster o texto visible. Devolvé la lista vacía solo si en la foto no hay ninguna persona. No describas a la persona.";
   - **salida estructurada** (`responseMimeType: application/json` + `responseSchema`): `{ candidatos: [{ nombre: string, confianza: number }] }`;
   - temperatura 0.
4. Por cada nombre se busca en TMDB con `GET /search/person` (método nuevo en `TmdbClient`, cacheado 1 hora). Se queda el primer resultado con `known_for_department = Acting`. **Si TMDB no encuentra al actor, ese candidato se descarta.** Así nunca se muestra un nombre que no sea un actor real del catálogo.
5. Se muestran los candidatos, **el más probable primero y destacado**:
   - foto y nombre de TMDB (no de Gemini);
   - confianza como "Alta", "Media" o "Baja". Con confianza baja se aclara "Puede no ser correcto";
   - links a `/persona/{id}` y botón de favorito.
6. **Si no queda ningún candidato**, se muestra el error **"Gemini no pudo detectar un actor famoso. Probá con otra foto."** con el formulario abierto para subir otra. Pasa en estos casos:
   - Gemini devolvió la lista vacía;
   - la respuesta vino bloqueada o malformada;
   - ningún nombre coincide con un actor de TMDB.

   La búsqueda igual cuenta para el tope diario, porque Gemini se llamó.

#### Configuración y seguridad

| Tema | Decisión |
|---|---|
| Key | `Gemini__ApiKey` en `deploy/.env`. Se suma vacía a `deploy/.env.example`. Localmente, con `dotnet user-secrets`. |
| Header | La key va en el header `x-goog-api-key`, **no en la URL**, para que no quede en logs. |
| Modelo | Configurable: `Gemini__Model`. Un modelo Flash con visión, porque es barato y rápido. **Confirmar el nombre vigente en la documentación de Google al implementar**, porque cambian seguido. |
| Sin key | La página muestra "La búsqueda por foto no está disponible" y el link no aparece en el menú. El resto del sitio funciona igual (mismo criterio que YouTube). |
| Acceso | Solo usuarios logueados. |
| Rate limit | Política nueva `RateLimits.Photo`: 5 por minuto por usuario. |
| Tope diario | 20 por usuario (`Gemini__DailyPerUser`) y 200 en total (`Gemini__DailyTotal`). Cuida la cuota gratuita. Se cuenta con la tabla `PhotoSearches`. |
| La foto | **No se guarda nunca:** se procesa en memoria y se descarta. En la base solo queda el hash. Aviso en la página: "La foto se envía a Google Gemini para analizarla y Lab3 no la guarda." |
| Tamaño | `[RequestSizeLimit(5 MB)]`. Gemini acepta hasta 20 MB por pedido, así que no hace falta redimensionar (y no se suman librerías de imágenes). |
| Respuesta de Gemini | Se valida contra el esquema. Si viene bloqueada (`finishReason: SAFETY` o `promptFeedback.blockReason`), vacía o malformada → "Gemini no pudo detectar un actor famoso. Probá con otra foto." Nunca se muestra texto libre de Gemini. |
| Errores del servicio | Timeout 20 s. Un 429 o 5xx lanza `GeminiUnavailableException` → "La búsqueda por foto no está disponible ahora. Probá más tarde." y log. Es otro mensaje porque el problema no es la foto. No se reintenta en el momento. |
| Tope alcanzado | "Llegaste al límite de búsquedas por foto de hoy." |
| CSP | Para mostrar la vista previa de la foto elegida antes de subirla hace falta `blob:` en `img-src`. Si no se quiere tocar la CSP, se sube sin vista previa. |
| Texto en la imagen | Una foto podría traer texto con instrucciones para el modelo. Lo mitigan la salida estructurada, que solo usemos nombres para buscar en TMDB y que Razor escape todo. |

#### Modelo

```
PhotoSearches  Id (PK), UserId (FK → AspNetUsers), ImageHash, CreatedAt, MatchedPersonId (FK → People, null)
               índice (UserId, CreatedAt)
```

Sirve para:
- el tope diario;
- poder ver en phpMyAdmin cuánto se usa;
- saber qué actor se eligió.

Al borrar la cuenta se borra en cascada. Si se borra la persona, `MatchedPersonId` queda en NULL.

#### Vistas

- `/personas/buscar-por-foto`:
  - formulario con `<input type="file" accept="image/jpeg,image/png,image/webp">`, que en el celular deja usar la cámara;
  - aviso de privacidad;
  - resultados en tarjetas.
- Link desde el buscador y desde `/personas`.

**Tests** (con `FakeGemini` en `Fakes.cs` y un `HttpMessageHandler` falso para el cliente real):

- Parseo de una respuesta real de ejemplo de `generateContent`.
- Con candidatos → se muestra primero el de mayor confianza.
- Confianza baja → se muestra igual, con la aclaración.
- Lista vacía → mensaje "Gemini no pudo detectar un actor famoso. Probá con otra foto."
- Respuesta bloqueada por seguridad → el mismo mensaje.
- JSON malformado → el mismo mensaje.
- Ningún candidato está en TMDB → el mismo mensaje.
- 429 → mensaje de servicio no disponible (distinto).
- La key va en el header y no en la URL.
- Validación de archivos:
  - un archivo que no es imagen (aunque diga `.jpg`) → rechazado;
  - más de 4 MB → rechazado.
- Anónimo → login.
- Sin anti-forgery → 400.
- La misma foto dos veces → Gemini se llama una sola vez.
- Tope diario.
- Un candidato que TMDB no encuentra se descarta.
- No se escribe ningún archivo en disco.
- Sin `Gemini__ApiKey` → la página avisa y no rompe.

---

## 4. Orden sugerido

```
19 ──► 20 ──► 21
        │
        └──► 22   (el paso 0 se puede hacer ya, en paralelo)
```

- **Primero el paso 0 de la fase 22.** Es una hora de prueba y define si la búsqueda por foto es viable tal como está pensada.
- **19 y 20** son chicas y dejan lista la base de datos para la 21.
- **21** es la más grande: lógica de detección, worker y cambios en el feed.
- **22** solo necesita la 20 para el botón de favorito en los resultados.

---

## 5. Impacto en infraestructura

| Tema | Cambio |
|---|---|
| Base de datos | Tablas nuevas `FavoriteTitles`, `People`, `FavoritePeople`, `RelatedReleases` y `PhotoSearches`, todas con FK. Columnas nuevas `Titles.CollectionId` y `Titles.CollectionName`. Una migración EF nueva por fase (`FavoritosTitulos`, `FavoritosPersonas`, `Novedades`, `BusquedaPorFoto`), aplicada sola al arrancar. |
| Variables de entorno | `Gemini__ApiKey`, `Gemini__Model`, `Gemini__DailyPerUser` y `Gemini__DailyTotal` en `deploy/.env` y vacías en `.env.example`. |
| Cuota de TMDB | El worker suma, como mucho, un pedido por saga y uno por actor distinto por día, a 4 por segundo. |
| Cuota de Gemini | Acotada por los topes diarios y el caché por hash. |
| Volúmenes | Ninguno nuevo: las fotos no se guardan. |
| Backups | Sin cambios: el `mysqldump` ya cubre las tablas nuevas. |
| CSP | Solo `blob:` en `img-src` si se quiere vista previa (fase 22). |
| Documentación | `CLAUDE.md`: Gemini en el stack, regla "Gemini solo sugiere nombres; todo se confirma en TMDB; la foto no se guarda", y filas 19 a 22 en Estado. `README`, `VERIFICACION.md` (pasos de prueba de cada fase) y "Acerca de" (mencionar Gemini). |

---

## 6. Decisiones

**Tomadas:**

1. **Favoritos públicos**, en el perfil, como las listas.
2. **Series y anime también se favoritean**, con el mismo botón y la misma tabla. Las novedades (fase 21) quedan solo para películas. "Temporada nueva de una serie favorita" sería una fase aparte.
3. **Búsqueda por foto con Gemini.** Siempre devuelve el mejor candidato. Si no hay nada pertinente: "Gemini no pudo detectar un actor famoso. Probá con otra foto."
4. **La cátedra permite usar Gemini.**

**Diferencias con lo planeado** (al implementar):

- La validación de la foto reusa `Avatars.Detect` tal como está, en vez de moverla a una clase `ImageSniffer`.
- No hay vista previa de la foto antes de subirla, así la CSP no cambia.
- El rango de "hoy" para los topes es de 24 horas corridas, no el día calendario.
- **Entrada:** una lupa flotante abajo a la derecha, en todas las páginas, abre un popup centrado que explica la función. En vez de links en `/personas` y en el buscador.
- **Foto por URL**, además de subirla: el servidor baja la imagen solo de IPs públicas (puertos 80/443, hasta 4 MB, 10 s). La IP se valida en el momento de conectar, también en los redirects (defensa contra SSRF).

**Pendientes** (si no hay cambios, se toma la recomendada):

5. **Ventana de "novedad":** recomendado, futuro + sin fecha + últimos 60 días.
6. **¿Avisar también en la campanita** cuando aparece una novedad? Recomendado: **no** por ahora. `Notifications.ActorId` hoy es obligatorio y pensado para usuarios. Las novedades se ven en `/actividad`.
