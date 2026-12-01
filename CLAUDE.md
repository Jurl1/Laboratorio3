# CLAUDE.md — Laboratorio 3

Contexto para Claude Code. Leer esto y `PLAN.md` antes de hacer cualquier cosa.

## Qué es

Trabajo práctico de la materia **Laboratorio 3** (UBP).
Sitio de reviews de películas, series y animes, estilo IMDb.
Autor: **Santiago Juri Nam**. Usar el nombre completo en README, footer, "Acerca de" y cualquier documento de entrega.

**`PLAN.md` (fases 0–8), `PLAN-2.md` (fases 9–18, features tipo IMDb) y `PLAN-3.md` (fases 19–22, favoritos y búsqueda por foto) son la fuente de verdad.** Si algo de este archivo choca con el plan, preguntar antes de decidir.

## Cómo trabajar conmigo

- Responder en español. Frases cortas y directas.
- Avanzar **una fase por vez** (fases en `PLAN.md` §9).
- Al terminar una fase:
  1. Verificar que compila y corre.
  2. Actualizar la sección **Estado** de este archivo.
  3. Proponer el mensaje de commit.
  4. Esperar mi OK antes de pasar a la siguiente fase.
- Si una decisión no está en el plan, preguntar. No inventar alcance.
- Ejemplos de código inline en la respuesta cuando explique algo.

## Stack

| Capa | Tecnología |
|---|---|
| Backend | ASP.NET Core MVC, .NET 10 LTS |
| Vistas | Razor + Bootstrap 5 + JS mínimo con `fetch` |
| DB | MySQL 8.4 LTS (`mysql:8.4`) + phpMyAdmin 5.2 (requisito de la cátedra) |
| ORM | EF Core + `MySql.EntityFrameworkCore` (Oracle; Pomelo no soporta EF 10), migraciones versionadas |
| Auth | ASP.NET Core Identity |
| APIs | TMDB, única fuente del catálogo (películas, series y anime) + YouTube (embed + Data API v3) + Gemini (solo búsqueda de actor por foto) |
| Deploy | Docker Compose en un LXC de Proxmox, expuesto con Cloudflare Tunnel |

## Entorno

**Desarrollo (esta PC, Windows):**
- Repo: `C:\Users\Santi\Documents\UBP\Laboratorio3`
- Remoto: `https://github.com/Jurl1/Laboratorio3` (rama `main`)
- MySQL y phpMyAdmin locales con Docker Desktop, usando el mismo compose.

**Producción (servidor casero):**
- Proxmox VE. Ya existen LXC `100` (media) y `101` (juegos). Este proyecto usa un LXC nuevo, `104` / `lab3` (el 102 está ocupado).
- URL pública: `https://lab3.juriserver.website`
- Tunnel de Cloudflare **propio** llamado `lab3`. No reutilizar el tunnel ni el Nginx Proxy Manager de los otros LXC.
- El LXC se borra entero cuando apruebe la materia. Nada de este proyecto debe quedar fuera del LXC salvo el tunnel y el DNS en Cloudflare.

**Claude Code corre en la PC, no en el servidor.** Para pasos en Proxmox o en el LXC: darme los comandos exactos para que yo los corra por SSH. No asumir acceso al servidor.

## Reglas que no se negocian

- **Secretos:** nunca en git. Van en `deploy/.env` (ya ignorado por `*.env` en `.gitignore`). Al repo solo sube `deploy/.env.example` con valores vacíos. Revisar `git status` antes de proponer un commit.
- **API keys:** solo del lado del servidor. Nunca en JS, vistas ni respuestas al navegador.
- **Contraseñas:** solo vía Identity. Nada de hashing propio.
- **Base de datos:** MySQL sin `ports:` publicados en producción. Se administra con **phpMyAdmin** (requisito obligatorio de la cátedra), publicado solo en `PMA_BIND` (LAN o `127.0.0.1`). Por el tunnel, solo detrás de Cloudflare Access. `root` no entra por phpMyAdmin.
- **SQL portable:** los tests corren en SQLite y el CI también en MySQL. Nada de SQL específico de un motor (sin índices filtrados, sin `jsonb`, nombres de columna sin comillas en los `CHECK`).
- **TMDB:** atribución obligatoria (logo + "This product uses the TMDB API but is not endorsed or certified by TMDB"). "Dónde ver" atribuye a JustWatch.
- **Una sola API de catálogo:** TMDB. No agregar Jikan, OMDb ni otras fuentes sin preguntar. El anime sale de TMDB (género `16` + keyword `210024`). A IMDb solo se linkea con `imdb_id`.
- **Gemini:** solo sugiere nombres a partir de una foto; cada nombre se confirma en TMDB y lo que se muestra sale de TMDB. La foto no se guarda (solo su hash). Key en `Gemini__ApiKey`, mandada en el header `x-goog-api-key`, nunca en la URL. Topes: 20 por usuario y 200 por sitio cada 24 h.
- **YouTube Data API:** ~100 búsquedas por día. Cachear 7 días por título. Trailers siempre por embed (`youtube-nocookie.com`), que no gasta cuota.
- **Formularios POST:** anti-forgery token siempre.
- **HTML de usuario:** no se acepta. Las reviews son texto plano escapado por Razor.

## Estructura objetivo

```
Laboratorio3/
├─ src/Lab3.Web/        Controllers, Views, Models, Services, Data
├─ tests/Lab3.Tests/    opcional
├─ deploy/
│  ├─ Dockerfile
│  ├─ docker-compose.yml
│  └─ .env.example
├─ PLAN.md
├─ CLAUDE.md
├─ .gitignore
└─ README.md
```

## Comandos

Desarrollo:

```powershell
# MySQL + phpMyAdmin locales (MySQL en 127.0.0.1:3306, usuario lab3 / "lab3_dev"; phpMyAdmin en http://localhost:8081)
docker compose -f deploy/docker-compose.yml -f deploy/docker-compose.dev.yml up -d db phpmyadmin

# Herramienta EF (local al repo, dotnet-tools.json)
dotnet tool restore

# Token de TMDB local (user-secrets, fuera del repo)
dotnet user-secrets --project src/Lab3.Web set "Tmdb:ReadAccessToken" "<token>"

# Correr la app
dotnet run --project src/Lab3.Web

# Tests (SQLite en memoria + TMDB/YouTube falsos; no necesitan MySQL ni keys). Con LAB3_TEST_MYSQL corren contra MySQL real.
dotnet test Laboratorio3.slnx

# Migraciones
dotnet ef migrations add <Nombre> --project src/Lab3.Web
dotnet ef database update --project src/Lab3.Web
```

Deploy (en el LXC, lo corro yo):

```bash
cd ~/Laboratorio3
git pull
docker compose -f deploy/docker-compose.yml --env-file deploy/.env up -d --build
docker compose -f deploy/docker-compose.yml logs -f app
```

## Estado

| Fase | Descripción | Estado |
|---|---|---|
| — | Plan de implementación | ✅ Hecho (`PLAN.md`) |
| 0 | Infra: LXC, Docker, tunnel, Hello World online | ✅ Hecho (LXC 104, tunnel `lab3` → `http://app:8080`) |
| 1 | Esqueleto: solución, Dockerfile, compose, base de datos, primera migración | ✅ Hecho (online en `https://lab3.juriserver.website`, migración `Inicial` aplicada) |
| 2 | Usuarios: registro, login, logout, perfil | 🧪 Código + tests OK. Falta probar en el server |
| 3 | Catálogo: TMDB (incluye anime), cache, home, búsqueda, detalle con trailer y link a IMDb | ✅ Online con TMDB real (home, búsqueda con anime, detalle con trailer, IMDb y dónde ver AR) |
| 4 | Reviews: CRUD, promedio, likes, spoilers | 🧪 Código + tests OK. Falta probar en el server |
| 5 | Bookmarks: estados, "Mis listas", perfil público | 🧪 Código + tests OK. Falta probar en el server |
| 6 | YouTube extra: pestaña "Videos" | ✅ Online: pestaña Videos trae reviews reales de YouTube |
| 7 | Pulido: responsive, "Acerca de", errores amigables | 🧪 Hecho. Revisado en navegador con datos falsos |
| 8 | Hardening y entrega: checklist de seguridad, backup, README, datos demo | 🧪 CSP/headers, rate limit, keys en volumen, servicio `backup`, README, `Demo__Seed`. Falta probar backup/restore en el server |
| Extra | Series: temporadas, episodios y reviews por episodio (`/titulo/serie/{id}/temporada/{n}/episodio/{e}`) | 🧪 Código + tests OK. Falta deploy |
| 9 | Series largas: nombres de temporada, paginación, miniaturas y nombres de episodio (`PLAN-2.md`) | 🧪 Código + tests OK. Falta verlo con TMDB real |
| 10 | Explorar: listas (popular, Top 100, en cines, próximos) y filtros | 🧪 Código + tests OK |
| 11 | Puntuar sin review, distribución de puntajes, Top Lab3 | 🧪 Código + tests OK |
| 12 | Personas: actores y equipo | 🧪 Código + tests OK |
| 13 | Detalle enriquecido: ficha técnica, sagas, galería | 🧪 Código + tests OK |
| 14 | Listas propias, diario, watchlist y "lo que se viene" | 🧪 Código + tests OK |
| 15 | Social: seguir, feed, comentarios, notificaciones | 🧪 Código + tests OK (notificaciones solo en el sitio, sin mail) |
| 16 | Perfil: estadísticas, avatar, importar IMDb, exportar | 🧪 Código + tests OK. Volumen `avatars` nuevo |
| 17 | Moderación y admin | 🧪 Código + tests OK. Falta definir `Admin__UserName` |
| 18 | UX y rendimiento: autocompletado, recomendaciones, CI | 🧪 Código + tests OK (sin output cache: ver PLAN-2 §7) |
| 19 | Favoritos de películas, series y anime (públicos), `/usuario/{u}/favoritos` (`PLAN-3.md`) | 🧪 Código + tests OK. Migración `FavoritosTitulos` |
| 20 | Favoritos de actores: tabla `People` + `FavoritePeople` | 🧪 Código + tests OK. Migración `FavoritosPersonas` |
| 21 | Novedades de favoritos en `/actividad` (sagas y actores), worker diario `FavoritesWatcher` | 🧪 Código + tests OK. Migración `Novedades` |
| 22 | Buscar actor por foto con Gemini: lupa flotante abajo a la derecha → popup (foto de la PC o URL), resultados en `/personas/buscar-por-foto` | 🧪 Código + tests OK con Gemini falso. Migración `BusquedaPorFoto`. Falta `Gemini__ApiKey` y la prueba con fotos reales (paso 0) |
| Extra | Migración a MySQL 8.4 + phpMyAdmin (requisito de la cátedra). Migración EF única `Inicial` | 🧪 Tests OK en SQLite; el CI los corre también en MySQL. Falta deploy (base nueva, vacía) |

## Pendientes a confirmar

- Stack de la cátedra: **phpMyAdmin es obligatorio** → la base es MySQL. Confirmar si piden algo más (versión de MySQL, entregar un `.sql`).
- Fecha de entrega.
- Si el registro necesita verificación por mail (requiere SMTP). Por ahora: sin verificación; "Olvidé mi contraseña" solo funciona si hay `Smtp__*`.
- Decisiones de `PLAN-2.md` §7: se tomaron las recomendadas (ver ahí). Revisarlas si la cátedra pide otra cosa.
