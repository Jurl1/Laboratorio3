# Lab3: reviews de películas, series y animes

Trabajo práctico de **Laboratorio 3** (Universidad Blas Pascal).
Autor: **Santiago Juri Nam**.

Sitio estilo IMDb: buscás un título, lo puntuás del 1 al 10, escribís tu review (con aviso de spoilers), das like a las reviews de otros y armás tus listas (Pendiente, Viendo, Visto, Abandonado).

- Producción: <https://lab3.juriserver.website>
- Plan completo: [`PLAN.md`](PLAN.md)

## Funcionalidades

| Página | Ruta |
|---|---|
| Inicio: tendencias de películas y series, anime popular, últimas reviews | `/` |
| Búsqueda con pestañas Películas / Series / Anime | `/buscar?q=` |
| Detalle: póster, trailer, reparto, dónde ver (AR), puntaje comunidad vs. TMDB, link a IMDb, reviews, videos de YouTube | `/titulo/{pelicula\|serie}/{id}` |
| Escribir o editar tu review | `/titulo/{tipo}/{id}/review` |
| Perfil público con reviews y listas | `/usuario/{usuario}` |
| Mis listas por estado | `/mis-listas` |
| Registro, login, perfil, cambio y recuperación de contraseña | `/cuenta/*` |
| Acerca de y atribuciones | `/acerca` |

Likes, bookmarks y puntajes rápidos se guardan con `fetch` (`POST /api/reviews/{id}/like`, `POST /api/bookmarks`, `POST /api/puntaje`), sin recargar la página.

### Funcionalidades tipo IMDb ([`PLAN-2.md`](PLAN-2.md), fases 9 a 18)

| Funcionalidad | Ruta |
|---|---|
| Temporadas y episodios con reviews propias; temporadas largas paginadas, órdenes alternativos y nombre original como subtítulo | `/titulo/serie/{id}/temporada/{n}[/episodio/{e}]`, `/titulo/serie/{id}/grupo/{id}` |
| Explorar: populares, Top 100, tendencias, en cines, próximos, en emisión, Top Lab3; filtros por género, años, puntaje, plataforma en AR, idioma y duración | `/explorar` |
| Puntuar con un click sin escribir review, distribución de puntajes, reviews ordenables y paginadas | detalle de cada título y episodio |
| Personas: biografía y filmografía; reparto y equipo completos | `/persona/{id}`, `/personas`, `/titulo/{tipo}/{id}/reparto` |
| Ficha técnica (clasificación, presupuesto, productoras), sagas y galería de imágenes | `/coleccion/{id}`, `/titulo/{tipo}/{id}/imagenes` |
| Listas propias (públicas o privadas, ordenables, con notas), diario y "Lo que se viene" | `/listas`, `/diario`, `/proximamente` |
| Seguir usuarios, actividad, comentarios en reviews y notificaciones | `/actividad`, `/reviews/{id}`, `/notificaciones` |
| Estadísticas, foto de perfil, importar puntajes de IMDb, exportar datos y borrar la cuenta | `/usuario/{u}/estadisticas`, `/cuenta/importar`, `/cuenta/exportar`, `/cuenta/borrar` |
| Moderación: denuncias, ocultar o borrar contenido, suspender cuentas | `/reportar`, `/admin` |
| Autocompletado del buscador, recomendaciones personales y tema claro u oscuro | toda la web |

### Favoritos y búsqueda por foto ([`PLAN-3.md`](PLAN-3.md), fases 19 a 22)

| Funcionalidad | Ruta |
|---|---|
| Favoritear películas, series y anime (♥ en la ficha). Públicos en el perfil | `/usuario/{u}/favoritos` |
| Favoritear actores (♥ en su página) | `/persona/{id}`, `/usuario/{u}/favoritos?ver=actores` |
| Novedades de favoritos en la actividad: otras entregas de la saga de una película favorita y películas nuevas de un actor favorito. Se revisan al favoritear y una vez por día | `/actividad?ver=favoritos` |
| Buscar un actor por foto con Gemini (lupa abajo a la derecha en todas las páginas), subiendo la foto o pegando una URL. Siempre muestra el más probable; cada nombre se confirma en TMDB y la foto no se guarda | lupa → popup, resultados en `/personas/buscar-por-foto` |

## Stack

- ASP.NET Core MVC (.NET 10), Razor, Bootstrap 5 y JS mínimo.
- MySQL 8.4 LTS con EF Core (`MySql.EntityFrameworkCore`, el proveedor oficial de Oracle). Las migraciones se aplican solas al arrancar.
- phpMyAdmin 5.2 para administrar la base.
- ASP.NET Core Identity para los usuarios (hash PBKDF2, bloqueo tras 5 intentos fallidos).
- TMDB como única fuente del catálogo, incluido el anime (género 16 + keyword 210024 u origen JP).
- YouTube: trailers embebidos con `youtube-nocookie.com`. La pestaña "Videos" usa la Data API v3 con 7 días de cache.
- Google Gemini (API de `generateContent`) solo para la búsqueda de actor por foto: sugiere nombres que se confirman en TMDB.
- Docker Compose en un LXC de Proxmox, publicado con Cloudflare Tunnel.

```
src/Lab3.Web/
  Controllers/    Home, Search, Titles, Account, Users, Api (fetch)
  Data/           AppDbContext, entidades, DemoSeeder
  Services/       Tmdb/ (cliente), Catalog/ (normaliza + cache), YouTube/, ApiCache, Email
  Infrastructure/ headers de seguridad, helpers de vistas
  Views/, wwwroot/
tests/Lab3.Tests/ tests de integración (SQLite en memoria + TMDB y YouTube falsos)
deploy/           Dockerfile, docker-compose.yml, .env.example
```

## Desarrollo local

Requisitos: .NET 10 SDK y Docker Desktop (para MySQL y phpMyAdmin).

```powershell
# MySQL + phpMyAdmin locales (solo en 127.0.0.1; phpMyAdmin en http://localhost:8081, usuario lab3 / lab3_dev)
docker compose -f deploy/docker-compose.yml -f deploy/docker-compose.dev.yml up -d db phpmyadmin

# Token de TMDB para el catálogo (queda fuera del repo)
dotnet user-secrets --project src/Lab3.Web set "Tmdb:ReadAccessToken" "<token>"

# Correr la app
dotnet run --project src/Lab3.Web

# Tests (SQLite en memoria: no necesitan MySQL ni API keys)
dotnet test Laboratorio3.slnx

# Los mismos tests contra un MySQL real (así corren también en GitHub Actions)
$env:LAB3_TEST_MYSQL = "Server=127.0.0.1;User=root;Password=lab3_dev_root"; dotnet test Laboratorio3.slnx

# Migraciones
dotnet tool restore
dotnet ef migrations add <Nombre> --project src/Lab3.Web
```

Sin token de TMDB, el sitio funciona igual y muestra un aviso en lugar del catálogo.

## Deploy (LXC 104)

Primera vez:

```bash
cd ~ && git clone https://github.com/Jurl1/Laboratorio3.git && cd Laboratorio3
cp deploy/.env.example deploy/.env && chmod 600 deploy/.env
nano deploy/.env    # completar CF_TUNNEL_TOKEN, MYSQL_PASSWORD y MYSQL_ROOT_PASSWORD (openssl rand -hex 24), Tmdb__ReadAccessToken, YouTube__ApiKey
docker compose -f deploy/docker-compose.yml --env-file deploy/.env up -d --build
```

Actualizar:

```bash
cd ~/Laboratorio3 && git pull
docker compose -f deploy/docker-compose.yml --env-file deploy/.env up -d --build
docker compose -f deploy/docker-compose.yml logs -f app
```

Servicios del compose (solo `phpmyadmin` publica un puerto, y únicamente en `PMA_BIND`):

| Servicio | Qué hace |
|---|---|
| `app` | La web en `:8080`. Data Protection keys en el volumen `dataprotection-keys` y fotos de perfil en `avatars`. |
| `db` | `mysql:8.4` (utf8mb4), datos en el volumen `mysqldata`. |
| `phpmyadmin` | `phpmyadmin:5.2`, administrador web de la base. Escucha en `PMA_BIND:8081`. |
| `backup` | `mysqldump` diario al volumen `backups` ([`deploy/backup.sh`](deploy/backup.sh)). Guarda 14 días. |
| `cloudflared` | Tunnel `lab3`: `lab3.juriserver.website` → `http://app:8080`. |

### Backups

```bash
# Backup manual ahora
docker compose -f deploy/docker-compose.yml exec backup bash /backup.sh once

# Ver los backups
docker compose -f deploy/docker-compose.yml exec backup ls -lh /backups /backups/last
```

Restaurar el último backup. **Pisa los datos actuales de la base:**

```bash
C="docker compose -f deploy/docker-compose.yml"
$C stop app
$C exec backup bash -c 'zcat /backups/last/"$MYSQL_DATABASE"-latest.sql.gz | mysql -h db -u "$MYSQL_USER" "$MYSQL_DATABASE"'
$C start app
```

También se puede: phpMyAdmin → base `lab3` → **Exportar** (descarga un `.sql`) o **Importar** (sube uno).

### phpMyAdmin (administrar la base)

[phpMyAdmin](https://www.phpmyadmin.net/) es el administrador web de la base MySQL: ver y editar tablas, correr SQL, exportar e importar.
Entrar con **Usuario `MYSQL_USER`** y **Contraseña `MYSQL_PASSWORD`** (los de `deploy/.env`). `root` no puede entrar por la web.

- **Desde la LAN:** en `deploy/.env` poner `PMA_BIND=<IP del LXC>` (verla con `hostname -I`), hacer `up -d` y abrir `http://<IP del LXC>:8081`.
- **Con túnel SSH** (dejando `PMA_BIND=127.0.0.1`): en la PC correr `ssh -L 8081:127.0.0.1:8081 root@<IP del LXC>` y abrir `http://localhost:8081`.
- **Desde internet (opcional, por ejemplo para mostrarlo en clase):**
  1. Cloudflare Zero Trust → Access → Applications → **Add an application** (Self-hosted), dominio `pma.juriserver.website`, política "Allow" solo con tu mail. Así Cloudflare pide un código por mail **antes** de llegar a phpMyAdmin.
  2. Tunnel `lab3` → Public Hostname → `pma.juriserver.website` → Service `http://phpmyadmin:80`.
  3. En `deploy/.env`: `PMA_ABSOLUTE_URI=https://pma.juriserver.website/` y `up -d`.

  Nunca publicarlo sin el paso 1: con el usuario de MySQL se puede borrar toda la base.

### Admin

Registrá tu usuario en el sitio, poné `Admin__UserName=<tu usuario>` en `deploy/.env` y reiniciá la app (`up -d`). Vas a ver "Panel de admin" en el menú de tu usuario.

### Fotos de perfil

Se guardan en el volumen `avatars`, que **no** entra en el `mysqldump`. Para respaldarlas:

```bash
docker run --rm -v lab3_avatars:/a -v "$PWD":/out alpine tar czf /out/avatars.tgz -C /a .
```

### Datos de demo

En `deploy/.env`, poné `Demo__Seed=true` y una `Demo__Password` (mínimo 8 caracteres) y reiniciá la app. Se crean los usuarios `cinefila`, `seriero` y `otaku_ar`, con reviews, likes y listas sobre títulos conocidos. Si ya existen, no se vuelven a crear.

## Seguridad

- Secretos solo en `deploy/.env`, ignorado por git. Las API keys nunca llegan al navegador.
- Contraseñas con Identity (PBKDF2). Mínimo 8 caracteres y bloqueo de 15 minutos tras 5 intentos fallidos.
- Rate limiting en login, registro y recuperación de contraseña: 10 por minuto por IP. La IP real llega con `ForwardedHeaders` detrás de Cloudflare.
- Anti-forgery token en todos los POST, incluidos los `fetch` (header `RequestVerificationToken`).
- Cookies `HttpOnly`, `SameSite=Lax` y `Secure` sobre HTTPS.
- Reviews en texto plano, escapadas por Razor. No se acepta HTML.
- Headers: `Content-Security-Policy` (solo imágenes de TMDB y YouTube, iframes de `youtube-nocookie.com`, sin scripts inline), `X-Frame-Options: DENY`, `nosniff`, `Referrer-Policy` y `Permissions-Policy`.
- Búsqueda por foto: solo con sesión, 5 por minuto y 20 por día por usuario (200 en todo el sitio). La foto se procesa en memoria y no se guarda; queda solo su hash SHA-256. La key de Gemini va en un header, nunca en la URL. Las imágenes por URL solo se bajan de IPs públicas (puertos 80/443, 4 MB, 10 s): la IP se valida al conectar, también en los redirects, así no se llega a la red interna (SSRF).
- MySQL sin puertos publicados. Solo `cloudflared` sale a internet. phpMyAdmin escucha solo en `PMA_BIND` (LAN o `127.0.0.1`), pide la contraseña de MySQL y no deja entrar a `root`.

## Atribuciones

- Datos de películas, series y anime: [TMDB](https://www.themoviedb.org/). *This product uses the TMDB API but is not endorsed or certified by TMDB.*
- "Dónde ver": datos de [JustWatch](https://www.justwatch.com/) a través de TMDB.
- Trailers y videos: YouTube.
- Búsqueda de actor por foto: Google Gemini.
- Links a IMDb por `imdb_id`. No se usan datos de IMDb.

## Baja

Ver [`PLAN.md` §12](PLAN.md): `pct destroy 104 --purge`, borrar el tunnel `lab3` y el CNAME en Cloudflare, y revocar las keys de TMDB y Google.
