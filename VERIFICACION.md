# Guía de verificación después del deploy

Pasos para comprobar en `https://lab3.juriserver.website` que todo funciona después de desplegar las fases 9 a 18.
Cada paso dice **qué hacer** y **qué tiene que pasar**. Si algo no da lo esperado, anotá el paso y pasame el log (ver §9).

Para las pruebas vas a necesitar **dos cuentas**: la tuya (`test123` sirve) y una segunda, por ejemplo `test456`, en otra ventana de incógnito o en otro navegador.

---

## 0. Antes del deploy: cambio de Postgres a MySQL (en el LXC)

La base pasa de PostgreSQL a **MySQL 8.4** (requisito de la cátedra: phpMyAdmin). La base nueva arranca **vacía**: las cuentas, reviews y listas de Postgres no se copian. El catálogo se vuelve a bajar solo de TMDB.

1. **Antes del `git pull`**, un último backup de Postgres por si querés guardarlo:
   ```bash
   cd ~/Laboratorio3
   docker compose -f deploy/docker-compose.yml exec backup /backup.sh
   docker run --rm -v lab3_backups:/b -v "$PWD":/out alpine cp /b/last/lab3-latest.sql.gz /out/postgres-final.sql.gz && ls -lh postgres-final.sql.gz
   ```
2. Traer el código y apagar todo:
   ```bash
   git pull
   docker compose -f deploy/docker-compose.yml down
   ```
3. Cambiar las variables de la base en `deploy/.env`. Las contraseñas se generan ahí mismo, no hace falta copiarlas a ningún lado:
   ```bash
   sed -i 's/^POSTGRES_/#POSTGRES_/' deploy/.env
   echo "MYSQL_DATABASE=lab3" >> deploy/.env
   echo "MYSQL_USER=lab3" >> deploy/.env
   echo "MYSQL_PASSWORD=$(openssl rand -hex 24)" >> deploy/.env
   echo "MYSQL_ROOT_PASSWORD=$(openssl rand -hex 24)" >> deploy/.env
   echo "PMA_BIND=127.0.0.1" >> deploy/.env
   echo "PMA_HOST_PORT=8081" >> deploy/.env
   grep -c '^MYSQL_' deploy/.env   # tiene que dar 4
   ```
4. Ver la contraseña para phpMyAdmin (solo en tu terminal, no la pegues en ningún chat):
   ```bash
   grep '^MYSQL_PASSWORD=' deploy/.env
   ```

## 1. Deploy y arranque
## 1. Deploy y arranque

```bash
cd ~/Laboratorio3 && git pull
docker compose -f deploy/docker-compose.yml --env-file deploy/.env up -d --build --remove-orphans
docker compose -f deploy/docker-compose.yml ps
docker compose -f deploy/docker-compose.yml logs app | grep -iE "migrat|admin|error|exception" | tail -20
```

**Tiene que pasar:**
- [ ] En `ps` aparecen `app`, `db`, `phpmyadmin`, `backup` y `cloudflared` como `running`, y `db` como `healthy` (la primera vez MySQL tarda ~30 s en inicializarse).
- [ ] En los logs se aplica la migración `Inicial` (crea todas las tablas en MySQL).
- [ ] Registrá de nuevo tu cuenta en el sitio (la base es nueva) y reiniciá la app: `docker compose -f deploy/docker-compose.yml restart app`. Ahí aparece `<tu usuario> ahora es admin.` en los logs.
- [ ] No hay ningún `Exception`.
- [ ] Se creó el volumen nuevo: `docker volume ls | grep lab3_avatars`.
- [ ] `curl -s https://lab3.juriserver.website/healthz` responde `"ok"`.

## 2. Seguridad básica (en la PC o en el LXC)

```bash
curl -sI https://lab3.juriserver.website/ | grep -iE "content-security|x-frame|nosniff|strict-transport"
```
- [ ] Aparecen los 4 headers.

En el navegador, con tu cuenta:
- [ ] **Salir** (menú de tu usuario → Salir) cierra la sesión sin error. **Antes de este deploy daba 400**: era el bug de los formularios sin token, que ya está corregido.
- [ ] Volvé a entrar.

## 3. Catálogo y series (fases 9, 12 y 13)

| # | Ir a | Tiene que pasar |
|---|---|---|
| 3.1 | `/titulo/serie/57775` (Chibi Maruko-chan) | Fila "Temporadas", con nombre y año en cada una. |
| 3.2 | `/titulo/serie/57775/temporada/99` | "Episodios 1–50 de N", paginación abajo y selector de temporadas con años. Episodios **sin imagen**: fondo de la serie apagado con "T99 E1" encima. **Título en español** (o en inglés si no hay) y **subtítulo en japonés** en cursiva. |
| 3.3 | Mismo lugar, buscador "Número o nombre": escribí `100` | Va directo al episodio 100. |
| 3.4 | Selector "Orden" (si aparece) | Abre el orden alternativo de TMDB con partes. |
| 3.5 | `/titulo/serie/1396/temporada/1/episodio/1` (Breaking Bad, Piloto) | "Piloto" con subtítulo *Pilot*, dirección y guion (Vince Gilligan), invitados, y links al episodio anterior y siguiente. |
| 3.6 | `/titulo/pelicula/603` (Matrix) | Columna derecha con "Ficha técnica" (clasificación, presupuesto, recaudación, países), "Parte de la saga", palabras clave y "Títulos similares" relevantes (ej: las secuelas). |
| 3.7 | En Matrix: "Reparto y equipo completos →" | Lista larga con fotos y el equipo agrupado (Dirección, Guion…). |
| 3.8 | Click en "Keanu Reeves" | `/persona/6384` con foto, biografía, edad, "Conocido por" y filmografía con pestañas. |
| 3.9 | En Matrix: "Ver la galería de imágenes →" | Fondos y pósters. Al hacer click se abre la original en otra pestaña. |
| 3.10 | En Matrix: "Parte de la saga" | `/coleccion/2344` con las películas en orden y "Viste X de N". |
| 3.11 | Serie en emisión, ej: `/titulo/serie/209867` (Frieren) | Si TMDB tiene el próximo episodio, aparece "Próximo episodio" con la fecha. |

## 4. Explorar (fase 10)

| # | Ir a | Tiene que pasar |
|---|---|---|
| 4.1 | Menú **Explorar → Top 100** (películas) | Pósters con **#1, #2…** y "Página 1 de 5". La página 5 termina en #100. |
| 4.2 | Pestañas Series y Anime, listas "En cines", "Próximos estrenos", "En emisión" | Cada una muestra resultados distintos. |
| 4.3 | Filtros: Ciencia ficción + años 1990–1999 + puntaje 7+ + ordenar por Puntaje → Aplicar | Películas de ciencia ficción de los 90 bien puntuadas. La URL tiene los filtros (se puede compartir). |
| 4.4 | Filtros: marcar el logo de Netflix (u otra plataforma) | Solo títulos de esa plataforma en Argentina. |
| 4.5 | En Matrix, click en una palabra clave | Explorar filtrado por esa keyword. |
| 4.6 | Menú Explorar → **Top Lab3** | Ranking de la comunidad (puede estar vacío si hay pocos puntajes). |

## 5. Puntajes y reviews (fases 11 y 4)

Con tu cuenta, en un título ya estrenado que no hayas puntuado:

- [ ] 5.1 Pasá el mouse por las estrellas (se iluminan) y hacé click en la 8: dice "Tu puntaje: 8/10", el promedio "Comunidad Lab3" se actualiza **sin recargar** y aparece el recuadro "Tu puntaje".
- [ ] 5.2 "Quitar" lo borra.
- [ ] 5.3 Barras "Puntajes de la comunidad" a la derecha, con la distribución del 1 al 10.
- [ ] 5.4 "Escribir review" con el texto **vacío** guarda solo el puntaje. Con texto de menos de 10 caracteres da error.
- [ ] 5.5 Pestaña Reviews: "Ordenar" (Más útiles, Recientes, Alto, Bajo) y "Ocultar las que tienen spoilers" cambian la lista.
- [ ] 5.6 Un título sin estrenar (ej: buscá algo de 2027) no deja puntuar ni escribir.
- [ ] 5.7 En `/explorar` o el inicio, el póster del título puntuado muestra tu puntaje en amarillo abajo a la derecha.

## 6. Listas, diario y perfil (fases 14 y 16)

- [ ] 6.1 En un título → "Tus listas y diario" → "＋ Nueva lista…" + nombre → Agregar. Avisa "Agregado a …".
- [ ] 6.2 `/listas` → abrir la lista → ▲▼ cambia el orden, "Nota" guarda, "Quitar" saca.
- [ ] 6.3 Editar la lista y marcarla como **privada**: desde la ventana de incógnito (sin sesión) `/listas/{id}` da 404.
- [ ] 6.4 En un título → "Lo vi el…" → Anotar. `/diario` lo muestra por mes y el título queda en tu watchlist como "Visto".
- [ ] 6.5 Marcá una serie en emisión como "Viendo" → `/proximamente` muestra el próximo episodio con "En N días".
- [ ] 6.6 `/cuenta/perfil` → subir una foto JPG o PNG: aparece en tu perfil y en tus reviews. Probá subir un `.txt` renombrado a `.png`: lo rechaza.
- [ ] 6.7 `/usuario/test123/estadisticas`: vistos por tipo, horas, géneros, décadas y "Tu 2026 en Lab3".
- [ ] 6.8 `/cuenta/exportar` baja un ZIP con 4 CSV.
- [ ] 6.9 Importar de IMDb (opcional): en imdb.com → Your ratings → Export → subí el CSV en `/cuenta/importar`. La página se actualiza sola hasta "Terminado" e informa cuántos títulos importó y cuántos salteó.

## 7. Social y moderación (fases 15 y 17)

Con las **dos cuentas**:

- [ ] 7.1 Desde `test456`, entrá a `/usuario/test123` → **＋ Seguir**. En `test123`, la campanita 🔔 muestra 1 y `/notificaciones` dice "empezó a seguirte".
- [ ] 7.2 `test456` marca como útil (♥) una review de `test123` y la comenta (link "💬 Comentar"). `test123` recibe las dos notificaciones.
- [ ] 7.3 `test456` → `/actividad` muestra lo que puntuó `test123`.
- [ ] 7.4 `test456` → en una review de `test123` → **Reportar** → motivo Spam → Enviar.
- [ ] 7.5 Con `admin`: menú de tu usuario → **Panel de admin** → Resumen con números → **Denuncias**: aparece la denuncia → "Ocultar".
- [ ] 7.6 La review ya no aparece en el título ni cuenta en el promedio. En Denuncias → Resueltas → "Volver a mostrar" la devuelve.
- [ ] 7.7 Admin → **Usuarios** → suspender a `test456`. Su sesión se cierra en menos de un minuto y al entrar ve "Tu cuenta está suspendida". Reactivalo después.
- [ ] 7.8 Admin → **Registro**: figuran las acciones de los pasos anteriores.
- [ ] 7.9 Moderación directa, sin denuncia: con `admin`, en cualquier review ajena aparece **🛡 Moderar** (Ocultar / Marcar con spoilers / Borrar). Probá "Marcar con spoilers" y después "Ocultar": la review desaparece y en **Registro** figura "Moderación directa" con un botón **Volver a mostrar**.
- [ ] 7.10 En una lista pública ajena también aparece **🛡 Moderar**, y en los comentarios de una review, **Ocultar** y **Borrar**. Con una cuenta común no se ve nada de esto.

## 7b. Favoritos y novedades (PLAN-3, fases 19 a 21)

- [ ] 7b.1 En la ficha de *Matrix* tocá **♡ Favorito**: pasa a **♥ En favoritos** sin recargar. Repetí con una serie y con un anime.
- [ ] 7b.2 Perfil → **♥ Favoritos →**: pestañas Películas, Series y Anime con lo que marcaste. Abrilo sin sesión (ventana privada): se ve igual, porque son públicos.
- [ ] 7b.3 Entrá a `/persona/6384` (Keanu Reeves) → **♡ Favorito**. Aparece en la pestaña **Actores**.
- [ ] 7b.4 `/actividad` → filtro **Mis favoritos**: si la saga o el actor tienen películas por estrenarse (o estrenadas hace menos de 60 días), aparece una tarjeta "♥ Novedad de tus favoritos" con la fecha y el motivo ("Nueva entrega de la saga…" o "Con … como …"). Si no hay ninguna, probá con un actor que tenga una película anunciada.
- [ ] 7b.5 En phpMyAdmin: tablas `FavoriteTitles`, `People`, `FavoritePeople` y `RelatedReleases` con filas; en `Titles`, la columna `CollectionId` llena para las películas de una saga.
- [ ] 7b.6 Logs de la app ~10 minutos después de arrancar: `Novedades de favoritos: N revisados, M nuevas`.
- [ ] 7b.7 Cuenta → **Exportar mis datos**: el zip trae `favoritos_titulos.csv` y `favoritos_actores.csv`.

## 7c. Buscar actor por foto (PLAN-3, fase 22, necesita `Gemini__ApiKey`)

- [ ] 7c.1 En cualquier página hay una **lupa amarilla abajo a la derecha**. Al tocarla se abre un popup en el centro que explica la búsqueda con IA. Sin la key dice "falta configurar Gemini en el servidor"; sin sesión, "Iniciá sesión para usarla".
- [ ] 7c.2 Con la key en `deploy/.env` y `up -d`, el popup tiene dos pestañas: **💻 Desde la PC** y **🔗 Desde una URL**. Subí una foto de un actor muy conocido: muestra **Lo más probable** con su foto de TMDB, la confianza y "También podría ser".
- [ ] 7c.2b Pestaña **Desde una URL**: pegá el link directo a una foto (clic derecho sobre una imagen → "Copiar dirección de imagen"). Da el mismo resultado. Con `http://192.168.0.151:8081` (phpMyAdmin) dice "No pudimos descargar la imagen de esa URL": las direcciones internas están bloqueadas.
- [ ] 7c.3 Subí una foto sin personas (un paisaje): aparece "Gemini no pudo detectar un actor famoso. Probá con otra foto."
- [ ] 7c.4 Subí un archivo que no es imagen renombrado a `.jpg`: "La foto tiene que ser JPG, PNG o WebP." (Gemini no se llama).
- [ ] 7c.5 Repetí la misma foto: el resultado sale al instante (cache) y el contador "Usaste N de 20" sube igual.
- [ ] 7c.6 En phpMyAdmin, tabla `PhotoSearches`: solo hash, fecha y actor; ninguna imagen.

## 8. Experiencia de uso (fase 18)

- [ ] 8.1 Escribí `matr` en el buscador de arriba: aparecen sugerencias con póster. Las flechas ↑↓ y Enter funcionan.
- [ ] 8.2 Con un puntaje de 8 o más, el inicio muestra "Porque le diste N a X" y, si tenés series en "Viendo", "Seguir viendo".
- [ ] 8.3 Pie de página → "☀ Tema claro" cambia el tema y se mantiene al navegar.
- [ ] 8.4 Desde el celular: el menú se pliega, los filtros de Explorar se pliegan y los pósters se ven bien.
- [ ] 8.5 GitHub → pestaña **Actions**: el workflow **CI** corrió en verde con tu último push.

## 9. phpMyAdmin (administrador de la base)

Para entrar desde la PC de tu casa: en `deploy/.env` cambiar `PMA_BIND=<IP del LXC>` (`hostname -I`) y hacer `up -d`. O dejarlo en `127.0.0.1` y usar `ssh -L 8081:127.0.0.1:8081 root@<IP del LXC>`.

- [ ] `http://<IP del LXC>:8081` (o `http://localhost:8081` con el túnel SSH) abre phpMyAdmin en español.
- [ ] Login con usuario `lab3` y la `MYSQL_PASSWORD`: a la izquierda aparece la base `lab3` con sus tablas (`AspNetUsers`, `Titles`, `Reviews`...).
- [ ] Login con `root` **falla** (está bloqueado a propósito).
- [ ] Pestaña **SQL**: `SELECT UserName, CreatedAt FROM AspNetUsers;` lista tu usuario.
- [ ] Abrir la tabla `Reviews` → **Estructura**: está el índice único `IX_Reviews_UserId_TitleId_EpisodeKey` y el check `CK_Reviews_Rating`.
- [ ] Exportar la base (pestaña **Exportar** → Continuar) descarga un `.sql`.
- [ ] Desde afuera de la LAN (celular con datos móviles) **no** se puede entrar, salvo que hayas hecho la configuración opcional con Cloudflare Access del README.

## 10. Backups (fase 8, con lo nuevo)

```bash
docker compose -f deploy/docker-compose.yml exec backup bash /backup.sh once
docker compose -f deploy/docker-compose.yml exec backup ls -lh /backups/last
# Fotos de perfil (no entran en mysqldump):
docker run --rm -v lab3_avatars:/a -v "$PWD":/out alpine tar czf /out/avatars.tgz -C /a . && ls -lh avatars.tgz
```
- [ ] Aparece `lab3-latest.sql.gz` con tamaño mayor a 0 y `avatars.tgz`.

## Si algo falla

```bash
docker compose -f deploy/docker-compose.yml logs app --since 10m | grep -iE "fail|error|exception" -A5 | tail -60
```

| Síntoma | Causa probable |
|---|---|
| `db` queda `unhealthy` o reiniciando | Falta `MYSQL_PASSWORD` o `MYSQL_ROOT_PASSWORD` en `deploy/.env`. Ver `docker compose -f deploy/docker-compose.yml logs db`. |
| La app no arranca: `Access denied for user 'lab3'` | Se cambió `MYSQL_PASSWORD` después de crear la base. MySQL guarda la del primer arranque: volver a la anterior o recrear la base. |
| El catálogo dice "no está disponible" | Token de TMDB vencido o mal copiado (`Tmdb__ReadAccessToken`). |
| No aparece "Panel de admin" | `Admin__UserName` no coincide con tu usuario, o falta reiniciar la app (`up -d`) o volver a entrar. |
| Error al subir la foto | Permisos del volumen: `docker compose -f deploy/docker-compose.yml exec app ls -ld /data/avatars` tiene que ser del usuario `app`. |
| Un formulario da "Pedido inválido" (400) | Recargá la página, porque el token vence al cambiar de sesión. Si sigue pasando, avisame qué formulario es. |
| La importación queda en "Procesando" | Reiniciá la app: retoma sola desde donde quedó. |

## Al final: borrar los datos viejos de Postgres

Cuando todo lo anterior esté bien, el volumen de Postgres ya no se usa. Borrarlo **no se puede deshacer**:

```bash
docker volume ls | grep lab3_pgdata && docker volume rm lab3_pgdata
docker image rm postgres:17-alpine prodrigestivill/postgres-backup-local:17 2>/dev/null
```
