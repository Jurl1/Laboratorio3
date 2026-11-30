# Laboratorio 3: plan de implementación, parte 2

**Proyecto:** Lab3, reviews de películas, series y animes
**Autor:** Santiago Juri Nam
**Base:** [`PLAN.md`](PLAN.md) (fases 0 a 8, ya online). Este plan suma las fases 9 a 18.
**Estado:** plan, sin código todavía

---

## 1. Objetivo

Llevar Lab3 a la altura de un sitio tipo IMDb:

1. Arreglar lo que se ve mal en series largas: temporadas raras, episodios sin imagen y "Episodio 1" sin nombre.
2. **Explorar:** listas (popular ahora, Top 100, en cines, próximos estrenos, en emisión) y filtros (género, año, puntaje, plataforma, idioma, etc.).
3. Sumar lo que hace a IMDb algo más que un catálogo: personas, puntuar sin escribir, distribución de puntajes, listas propias, seguir usuarios, comentarios, estadísticas, importar y exportar datos y moderación.

Las reglas de [`CLAUDE.md`](CLAUDE.md) no cambian. Las más importantes acá:

- **TMDB sigue siendo la única fuente del catálogo.** No hay premios, trivia, errores de rodaje ni puntaje de IMDb: TMDB no los tiene y no se suman otras APIs (OMDb, etc.).
- Todo lo que viene de TMDB se cachea en `ApiCache`.
- Ninguna API key llega al navegador.
- Texto de usuario siempre en texto plano. Anti-forgery en todos los POST.

---

## 2. Diagnóstico de los problemas actuales

| Problema | Causa real | Solución (fase 9) |
|---|---|---|
| "Faltan temporadas" (ej: *Chibi Maruko-chan* muestra T1, T2, T3, T99) | TMDB carga así esa serie: `number_of_seasons = 4` y la temporada 99 tiene **1558 episodios** (1995 a hoy). No es un bug nuestro. | Mostrar el nombre de TMDB y los años en lugar de "T99". Paginar la temporada. Ofrecer **episode groups** de TMDB (órdenes alternativos por año o arco) cuando existan. |
| Episodios sin miniatura | `still_path = null` en TMDB para esos episodios. | Reemplazo en cascada: still → backdrop de la serie → póster de la temporada → placeholder con el número. |
| Episodios llamados "Episodio 1", "Episodio 2" | TMDB devuelve ese texto genérico cuando no hay traducción a `es-MX`. | **Título en español y, como subtítulo, el nombre en su idioma original** (ej: japonés en anime). Si no hay español, se usa el inglés como título. Ver fase 9. |
| Temporada enorme en una sola página | Lista de 1558 episodios sin paginar. | Paginar de a 50 y agregar un buscador de episodio por número o nombre. |

---

## 3. Qué ofrece TMDB y qué no

Sirve para decidir qué features son posibles sin otra API.

| Feature tipo IMDb | ¿TMDB lo tiene? | Endpoint |
|---|---|---|
| Popular, mejor puntuadas, en cines, próximos | Sí | `/movie/{popular,top_rated,now_playing,upcoming}` (con `region=AR`) |
| Series en emisión hoy o esta semana | Sí | `/tv/{popular,top_rated,airing_today,on_the_air}` |
| Tendencias del día o la semana | Sí | `/trending/{movie,tv,person,all}/{day,week}` |
| Búsqueda avanzada con filtros | Sí | `/discover/{movie,tv}` + `/genre/{movie,tv}/list` + `/watch/providers/{movie,tv}?watch_region=AR` |
| Actores y directores (bio, filmografía) | Sí | `/person/{id}?append_to_response=combined_credits,external_ids,images`, `/person/popular` |
| Reparto y equipo completos | Sí | `credits` (ya lo pedimos) |
| Sagas y colecciones | Sí | `belongs_to_collection` + `/collection/{id}` |
| Clasificación por edad (ATP, +13…) | Sí | `/movie/{id}/release_dates`, `/tv/{id}/content_ratings` |
| Galería de imágenes | Sí | `/movie/{id}/images`, `/tv/{id}/images` |
| Presupuesto, recaudación, productoras, países, idiomas | Sí | Ya viene en el detalle (no lo mostramos) |
| Keywords navegables | Sí | `keywords` (ya lo pedimos) + `discover?with_keywords=` |
| Detalle de episodio (director, invitados) | Sí | `/tv/{id}/season/{s}/episode/{e}` |
| Órdenes alternativos de episodios | Sí | `/tv/{id}/episode_groups`, `/tv/episode_group/{id}` |
| Próximo episodio de una serie | Sí | `next_episode_to_air` en el detalle de la serie |
| Buscar por ID de IMDb (para importar) | Sí | `/find/{imdb_id}?external_source=imdb_id` |
| Reviews externas (en inglés) | Sí | `/movie/{id}/reviews` (opcional, sección aparte) |
| Puntaje de IMDb | **No** | Solo con OMDb u otra fuente: fuera de las reglas |
| Premios (Oscar, etc.), trivia, errores, frases | **No** | Fuera de alcance |
| Taquilla semanal | **No** | Solo el total (`revenue`) |

---

## 4. Fases

Esfuerzo estimado: **S** = medio día · **M** = 1 a 2 días · **L** = 3 días o más.
Prioridad: **P1** = conviene tenerlo para la entrega · **P2** = suma mucho · **P3** = si sobra tiempo.

| # | Fase | Prioridad | Esfuerzo |
|---|---|---|---|
| 9 | Series largas: correcciones | P1 | M |
| 10 | Explorar: listas y filtros | P1 | L |
| 11 | Puntuar sin review, distribución y Top de la comunidad | P1 | M |
| 12 | Personas: actores y equipo | P2 | M |
| 13 | Detalle enriquecido | P2 | M |
| 14 | Listas propias, diario y watchlist mejorada | P2 | L |
| 15 | Social: seguir, feed, comentarios, notificaciones | P2 | L |
| 16 | Perfil: estadísticas, avatar, importar y exportar | P3 | M |
| 17 | Moderación y admin | P2 | M |
| 18 | UX y rendimiento | P3 | M |

Cada fase se cierra igual que antes: compila, pasan los tests, se actualiza el estado en `CLAUDE.md` y se propone el commit.

---

### Fase 9: series largas (P1 · M)

**Resultado verificable:** *Chibi Maruko-chan* se navega bien. Las temporadas tienen nombre y años, la temporada 99 está paginada, y los episodios tienen imagen, título en español y subtítulo en japonés.

- **Nombres de temporada:** usar el `name` de TMDB y los años ("Temporada 99 · 1995–hoy") en las pestañas, en lugar de `T99`. Si hay más de 8 temporadas, usar un `<select>` en lugar de pestañas.
- **Paginación:** `?pagina=` de a 50 episodios y un buscador dentro de la temporada (número o texto). Saltar a un episodio por número.
- **Episode groups:** si TMDB tiene grupos para la serie (ej: "Por año" o "Arcos"), ofrecer un selector "Orden: Temporadas TMDB / {grupo}". Ruta: `/titulo/serie/{id}/grupo/{groupId}`.
- **Nombres de episodio: título en español y subtítulo en el idioma original.**
  - **Título:** el nombre en `es-MX`. Si TMDB solo tiene el genérico "Episodio N" (`^Episodio \d+$`), se usa el de `en-US`. Si tampoco hay, queda "Episodio N".
  - **Subtítulo:** el nombre en el idioma original de la serie (`original_language` del detalle: `ja` → `ja-JP`, `ko` → `ko-KR`, etc.). Se muestra debajo, más chico y en gris, solo si es distinto del título.
  - Ejemplo: **"La pequeña Maruko va a la playa"**, con el subtítulo *まる子、海へ行く* debajo.
  - Aplica en la lista de la temporada, en el detalle del episodio (`<h1>` + subtítulo), en el formulario de review y en las tarjetas "T1 E3".
  - La sinopsis va en español, con el inglés como respaldo. No se muestra la sinopsis en el idioma original.
  - Costo: hasta 2 pedidos extra por temporada (`en-US` y el idioma original), cacheados 24 h aparte (`tmdb:v1:tv:{id}:season:{n}:{idioma}`). Si la serie ya es en español o en inglés, no se pide nada extra.
  - **Modelo:** `Episode` suma `OriginalName` (para mostrar el subtítulo en el perfil y en el home sin volver a TMDB).
- **Miniaturas:** still → backdrop de la serie → póster de la temporada → placeholder.
- **Detalle de episodio:** usar `/tv/{id}/season/{s}/episode/{e}` para mostrar director, guion e invitados.
- **"Próximo episodio"** en el detalle de la serie, desde `next_episode_to_air`.

**Modelo:** `Episode.OriginalName` (columna nueva, nullable).
**Tests:** fake con temporada de 120 episodios (paginación); nombres genéricos (título en inglés + subtítulo en japonés); serie en inglés (sin subtítulo y sin pedidos extra); episodio sin still (reemplazo).

---

### Fase 10: explorar listas y filtros (P1 · L)

**Resultado verificable:** `/explorar` permite ver "Top 100 películas", "Series en emisión", "Anime de los 90 con más de 8 en Crunchyroll", etc., con paginación y URL compartible.

**Listas fijas** (`/explorar/{tipo}/{lista}`):

| Lista | Películas | Series | Anime |
|---|---|---|---|
| Popular ahora | `/movie/popular` | `/tv/popular` | `discover` género 16 + keyword anime, por popularidad |
| Top 100 | `/movie/top_rated` páginas 1–5 | `/tv/top_rated` páginas 1–5 | `discover` por `vote_average`, mínimo de votos |
| Tendencias hoy / semana | `/trending/movie/{day,week}` | `/trending/tv/{day,week}` | — |
| En cines (AR) | `/movie/now_playing?region=AR` | — | — |
| Próximos estrenos (AR) | `/movie/upcoming?region=AR` | — | — |
| En emisión hoy / esta semana | — | `/tv/airing_today`, `/tv/on_the_air` | idem, filtrado a anime |
| Top Lab3 (comunidad) | Base propia (fase 11) | Base propia | Base propia |

**Filtros** (`/explorar?tipo=pelicula&genero=28,878&desde=1990&hasta=1999&min=7&votos=500&plataforma=8&orden=puntaje`), que usan `/discover`:

| Filtro | Parámetro TMDB |
|---|---|
| Géneros (incluir / excluir) | `with_genres`, `without_genres` |
| Año o década | `primary_release_date.gte/lte` (películas), `first_air_date.gte/lte` (series) |
| Puntaje mínimo y mínimo de votos | `vote_average.gte`, `vote_count.gte` |
| Plataforma en Argentina (Netflix, Max, Prime…) | `with_watch_providers` + `watch_region=AR` |
| Tipo de acceso (suscripción, alquiler, gratis) | `with_watch_monetization_types` |
| Idioma original / país | `with_original_language`, `with_origin_country` |
| Duración | `with_runtime.gte/lte` |
| Clasificación por edad (AR) | `certification` + `certification_country=AR` |
| Estado de la serie (en emisión, finalizada) | `with_status` |
| Ordenar por | `popularity`, `vote_average`, `primary_release_date`, `revenue`, `vote_count` |

- UI: panel de filtros a la izquierda en desktop (colapsable en mobile), grilla de pósters, paginación "Anterior / Siguiente", chips con los filtros activos y botón "Limpiar".
- Géneros y plataformas de AR se piden a TMDB y se cachean 7 días.
- Cache por combinación de filtros (hash), 6 h. Se validan y normalizan los parámetros para que URLs raras no generen pedidos infinitos a TMDB.
- Links "Ver más →" desde cada fila del home hacia su lista.
- Navbar: entrada "Explorar" con un menú (Películas / Series / Anime / Top 100).

**Modelo:** sin cambios.
**Tests:** cada lista llama al endpoint correcto; los filtros arman la URL de `discover` correcta; parámetros inválidos se ignoran.

---

### Fase 11: puntuar sin review, distribución y Top de la comunidad (P1 · M)

Como en IMDb: se puede **solo puntuar** (un click en las estrellas) o puntuar y escribir.

- `Review.Body` pasa a ser opcional. En la UI, "Tu puntaje" (estrellas 1–10, por `fetch`) queda separado de "Escribir review".
- Las listas de reviews muestran solo las que tienen texto. Los promedios cuentan todos los puntajes.
- **Distribución de puntajes:** barras del 1 al 10 en el detalle de título y episodio (`GROUP BY Rating`), sin JS: barras con CSS.
- **Top Lab3:** ranking con promedio bayesiano, la fórmula de IMDb: `WR = v/(v+m)·R + m/(v+m)·C` (v = votos del título, R = su promedio, C = promedio general, m = mínimo de votos). Una vista por tipo.
- **Ordenar y filtrar reviews:** más útiles, más recientes, puntaje alto o bajo, ocultar spoilers. Paginadas de a 20.
- "Útil" (los likes actuales) se muestra como "A 12 personas les resultó útil".

**Modelo:** `Body` nullable. Índice en `(TitleId, Rating)`.
**Decisión a confirmar:** si se permite puntuar sin texto (recomendado: sí).

---

### Fase 12: personas (P2 · M)

- `/persona/{id}`: foto, biografía (con fallback a inglés), fecha y lugar de nacimiento, link a IMDb, "Conocido por" y filmografía completa (actuación y equipo), agrupada por año y filtrable por película o serie.
- En el detalle de cada título: los nombres del reparto pasan a ser links. Nueva página `/titulo/{tipo}/{id}/reparto` con el reparto y el equipo completos (director, guion, música, fotografía…).
- Búsqueda: pestaña "Personas" (`/search/multi` ya las trae y hoy se descartan).
- `/explorar/personas`: populares (`/person/popular`).
- Cache: persona 7 días.

**Modelo:** sin cambios: las personas no se guardan, solo se cachean.

---

### Fase 13: detalle enriquecido (P2 · M)

- **Ficha técnica:** clasificación AR (ATP, +13, +16, +18), presupuesto y recaudación (películas), productoras y cadenas (series), países, idiomas y estado (en emisión, finalizada, cancelada).
- **Saga o colección:** "Parte de la saga *Matrix*" → `/coleccion/{id}` con todas las películas en orden y tu progreso ("viste 2 de 4").
- **Keywords** como chips → `/explorar?keyword=…`.
- **Galería:** pósters y fondos (`/images`), en un modal sin dependencias nuevas.
- **Videos de TMDB:** además del trailer principal, teasers y clips oficiales.
- **Reviews externas** (opcional): las de TMDB, en inglés, en una pestaña aparte y marcadas como externas.

**Modelo:** `Title` suma `Certification`, `Status` y `CollectionId` (para filtros y para la página de saga).

---

### Fase 14: listas propias, diario y watchlist (P2 · L)

- **Listas personalizadas**, como en IMDb: nombre, descripción, pública o privada, orden manual (arrastrar o con flechas, guardado por `fetch`) y una nota por título. Rutas: `/listas/{id}` y `/usuario/{u}/listas`.
- Botón "Agregar a una lista…" en el detalle y en cada póster (menú contextual).
- **Diario de lo que viste** (estilo Letterboxd): registrar fecha de visionado y si fue un "re-visionado". Vista por mes.
- **Watchlist mejorada:** los bookmarks actuales se renombran en la UI (Watchlist = "Pendiente"). Se puede filtrar por "disponible en mi plataforma" y ordenar por fecha de estreno.
- **"Lo que se viene":** calendario con los próximos episodios de las series que estás "Viendo" (`next_episode_to_air`) y los próximos estrenos de tu watchlist.

**Modelo:**
```
UserLists      Id, UserId (FK), Name, Description, IsPublic, CreatedAt, UpdatedAt
UserListItems  ListId (FK), TitleId (FK), Position, Note, AddedAt     PK (ListId, TitleId)
WatchLogs      Id, UserId (FK), TitleId (FK), EpisodeId (FK, null), WatchedOn (date), IsRewatch
```

---

### Fase 15: social (P2 · L)

- **Seguir usuarios:** botón en el perfil, contadores de seguidores y seguidos.
- **Feed** `/actividad`: reviews, puntajes y listas nuevas de quienes seguís, paginado.
- **Comentarios en reviews:** un nivel de respuesta, en texto plano, con borrado propio. Rate limit en la creación.
- **Notificaciones en el sitio:** te siguieron, les gustó o comentaron tu review, se estrenó algo de tu watchlist. Campanita con contador en la navbar (`fetch` liviano, sin websockets).
- **Mail** (opcional, solo si hay SMTP): resumen semanal de estrenos de tu watchlist.

**Modelo:**
```
UserFollows     FollowerId (FK), FollowedId (FK), CreatedAt           PK (FollowerId, FollowedId)
ReviewComments  Id, ReviewId (FK), UserId (FK), Body, CreatedAt, UpdatedAt
Notifications   Id, UserId (FK), Type, ActorId (FK, null), ReviewId (null), TitleId (null), CreatedAt, ReadAt (null)
```

---

### Fase 16: perfil, estadísticas, importar y exportar (P3 · M)

- **Estadísticas** `/usuario/{u}/estadisticas`: títulos vistos, horas, distribución de tus puntajes, géneros y décadas favoritos, directores y actores que más viste, y "tu año en Lab3". Gráficos con barras CSS o SVG generado en el servidor (la CSP no permite librerías externas).
- **Avatar:** subida de imagen. Se redimensiona a 256×256 WebP, se guarda en un volumen (`/data/avatars`) y se sirve desde el propio sitio, así la CSP no cambia. Hasta 2 MB, solo JPG, PNG o WebP, y se valida el contenido real del archivo.
- **Importar de IMDb:** el usuario sube el CSV que exporta IMDb ("Your ratings"). Cada `tt…` se busca en TMDB con `/find` y se crean los puntajes. Se procesa en segundo plano con progreso y un límite de pedidos por segundo.
- **Exportar mis datos:** CSV con reviews, puntajes, listas y diario.
- **Borrar mi cuenta:** con confirmación por contraseña. El cascade ya borra todo lo asociado.

**Modelo:** `ApplicationUser.AvatarPath`. Tabla `ImportJobs` (estado y progreso).
**Decisión a confirmar:** guardar avatares en un volumen nuevo (recomendado) o no tener avatares.

---

### Fase 17: moderación y admin (P2 · M)

Ya estaba como opcional en `PLAN.md` §7. Con comentarios y listas públicas pasa a ser necesario.

- Rol **Admin**: el primer admin se crea por variable de entorno (`Admin__UserName`).
- **Reportar** reviews, comentarios y listas (motivo: spoiler sin marcar, ofensivo, spam).
- **Panel** `/admin`: reportes pendientes (ocultar, borrar o descartar), usuarios (suspender o reactivar) y métricas básicas (usuarios, reviews por día, uso de cuota de TMDB y YouTube).
- Un admin puede **marcar como spoiler** una review ajena.
- Registro de acciones de moderación.

**Modelo:**
```
Reports          Id, ReporterId (FK), TargetType, TargetId, Reason, CreatedAt, ResolvedAt (null), ResolvedById (null), Resolution
ModerationLog    Id, AdminId (FK), Action, TargetType, TargetId, CreatedAt
ApplicationUser  + SuspendedUntil (null)
Reviews          + IsHidden
```

---

### Fase 18: UX y rendimiento (P3 · M)

- **Autocompletado** en el buscador: `GET /api/sugerencias?q=` con debounce de 250 ms, que devuelve títulos y personas. Cache de 1 h.
- **Recomendaciones personales** en el home: "Porque le diste 9 a *Matrix*…" (recomendaciones de TMDB de tus títulos mejor puntuados) y "Seguir viendo" (series en "Viendo").
- **Tema claro y oscuro** con toggle guardado en una cookie.
- **Imágenes responsive:** `srcset` con tamaños de TMDB (w185, w342, w500) y `loading="lazy"` en todo.
- **Output cache** para páginas anónimas (home, explorar, detalle sin login), de 5 a 10 minutos.
- **Limpieza del cache:** tarea en segundo plano que borra `ApiCache` vencido cada noche.
- **CI:** GitHub Actions corre `dotnet test` en cada push (el plan original lo tenía como opcional).
- **Accesibilidad:** revisar contraste, foco visible y navegación por teclado en filtros y modales.

---

## 5. Orden sugerido

```
9 ──► 10 ──► 11 ──► 12 ──► 13
                     │
                     ├──► 14 ──► 15 ──► 17
                     │
                     └──► 16        18 (en cualquier momento)
```

- **Para la entrega** (si hay poco tiempo): 9, 10 y 11. Es lo que más se nota: explorar el catálogo y puntuar rápido.
- **Siguiente bloque:** 12 y 13, que son datos de TMDB sin tablas nuevas y tienen poco riesgo.
- **Lo más grande:** 14, 15 y 17, que suman tablas y requieren moderación. Conviene hacer la 17 apenas se habiliten los comentarios.

---

## 6. Impacto en infraestructura

| Tema | Cambio |
|---|---|
| Cuota de TMDB | Sin límite diario, pero hay rate limit por segundo. Con el cache actual alcanza. El importador de IMDb (fase 16) necesita su propio límite. |
| Cuota de YouTube | Sin cambios (solo la pestaña Videos). |
| Volúmenes | Nuevo `avatars` (fase 16), si se aprueba. |
| Base de datos | 6 a 8 tablas nuevas, todas con FK y cascade. Migraciones automáticas como hasta ahora. |
| Backups | Sin cambios: el dump de la base (hoy `mysqldump`) ya cubre todo. Los avatares van en su propio volumen (sumarlos al backup si se aprueban). |
| CSP | Sin cambios: avatares e íconos se sirven desde el propio dominio. |

---

## 7. Decisiones tomadas

Se implementaron las fases 9 a 18 tomando las opciones recomendadas:

1. **Puntuar sin escribir review** (fase 11): **sí**, como IMDb. La review con texto es opcional.
2. **Avatares** (fase 16): **sí**, con subida de archivos. Se valida el contenido real (JPG, PNG o WebP, hasta 2 MB), sin librerías nuevas, y se guardan en el volumen `avatars`.
3. **Comentarios y seguidores** (fase 15): **sí**, con moderación (fase 17) desde el principio.
4. **Mails de notificación** (fase 15): **no**. Las notificaciones son solo dentro del sitio (campanita).
5. **Reviews externas de TMDB** (fase 13): **no se muestran**, porque están en inglés.
6. **Fecha de entrega:** sigue pendiente.

Diferencias con lo planeado:

- **Fase 13:** no se guardan clasificación, estado ni saga en `Title`: salen del detalle cacheado de TMDB, así que no hizo falta.
- **Fase 16:** no se muestran directores y actores más vistos, porque requeriría pedir los créditos de cada título visto. Las horas cuentan solo películas.
- **Fase 18:** no hay *output cache* para anónimos, porque las páginas llevan tokens anti-forgery por usuario y cachearlas rompería los formularios. Ya se cachean todas las respuestas de TMDB en `ApiCache`, y el autocompletado se cachea 5 minutos en el navegador.
