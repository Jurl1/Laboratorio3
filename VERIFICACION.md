# Guía de verificación después del deploy

Pasos para comprobar en `https://lab3.juriserver.website` que todo funciona después de desplegar las fases 9 a 18.
Cada paso dice **qué hacer** y **qué tiene que pasar**. Si algo no da lo esperado, anotá el paso y pasame el log (ver §9).

Para las pruebas vas a necesitar **dos cuentas**: la tuya (`test123` sirve) y una segunda, por ejemplo `test456`, en otra ventana de incógnito o en otro navegador.

---

## 0. Antes del deploy (en el LXC)

1. Agregá la variable nueva a `deploy/.env`:
   ```bash
   cd ~/Laboratorio3
   grep -q '^Admin__UserName=' deploy/.env || echo 'Admin__UserName=test123' >> deploy/.env
   ```
   Si querés otro usuario como admin, cambialo con `nano deploy/.env`. Tiene que ser una cuenta que ya exista.
2. Opcional, antes de migrar: un backup manual de la base.
   ```bash
   docker compose -f deploy/docker-compose.yml exec backup /backup.sh
   ```

## 1. Deploy y arranque

```bash
cd ~/Laboratorio3 && git pull
docker compose -f deploy/docker-compose.yml --env-file deploy/.env up -d --build
docker compose -f deploy/docker-compose.yml ps
docker compose -f deploy/docker-compose.yml logs app | grep -iE "migrat|admin|error|exception" | tail -20
```

**Tiene que pasar:**
- [ ] En `ps` aparecen `app`, `db`, `backup` y `cloudflared` como `running`, y `db` como `healthy`.
- [ ] En los logs se aplican estas migraciones: `FechaDeEstreno`, `EpisodiosYReviewsDeEpisodio`, `NombreOriginalDeEpisodio` y `ModeracionListasSocial`. Las que ya estaban aplicadas no aparecen.
- [ ] Aparece `test123 ahora es admin.` (o tu usuario).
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
- [ ] 7.5 Con `test123` (admin): menú de tu usuario → **Panel de admin** → Resumen con números → **Denuncias**: aparece la denuncia → "Ocultar".
- [ ] 7.6 La review ya no aparece en el título ni cuenta en el promedio. En Denuncias → Resueltas → "Volver a mostrar" la devuelve.
- [ ] 7.7 Admin → **Usuarios** → suspender a `test456`. Su sesión se cierra en menos de un minuto y al entrar ve "Tu cuenta está suspendida". Reactivalo después.
- [ ] 7.8 Admin → **Registro**: figuran las acciones de los pasos anteriores.

## 8. Experiencia de uso (fase 18)

- [ ] 8.1 Escribí `matr` en el buscador de arriba: aparecen sugerencias con póster. Las flechas ↑↓ y Enter funcionan.
- [ ] 8.2 Con un puntaje de 8 o más, el inicio muestra "Porque le diste N a X" y, si tenés series en "Viendo", "Seguir viendo".
- [ ] 8.3 Pie de página → "☀ Tema claro" cambia el tema y se mantiene al navegar.
- [ ] 8.4 Desde el celular: el menú se pliega, los filtros de Explorar se pliegan y los pósters se ven bien.
- [ ] 8.5 GitHub → pestaña **Actions**: el workflow **CI** corrió en verde con tu último push.

## 9. Backups (fase 8, con lo nuevo)

```bash
docker compose -f deploy/docker-compose.yml exec backup /backup.sh
docker compose -f deploy/docker-compose.yml exec backup ls -lh /backups/last
# Fotos de perfil (no entran en pg_dump):
docker run --rm -v lab3_avatars:/a -v "$PWD":/out alpine tar czf /out/avatars.tgz -C /a . && ls -lh avatars.tgz
```
- [ ] Aparece `lab3-latest.sql.gz` con tamaño mayor a 0 y `avatars.tgz`.

## Si algo falla

```bash
docker compose -f deploy/docker-compose.yml logs app --since 10m | grep -iE "fail|error|exception" -A5 | tail -60
```

| Síntoma | Causa probable |
|---|---|
| El catálogo dice "no está disponible" | Token de TMDB vencido o mal copiado (`Tmdb__ReadAccessToken`). |
| No aparece "Panel de admin" | `Admin__UserName` no coincide con tu usuario, o falta reiniciar la app (`up -d`) o volver a entrar. |
| Error al subir la foto | Permisos del volumen: `docker compose -f deploy/docker-compose.yml exec app ls -ld /data/avatars` tiene que ser del usuario `app`. |
| Un formulario da "Pedido inválido" (400) | Recargá la página, porque el token vence al cambiar de sesión. Si sigue pasando, avisame qué formulario es. |
| La importación queda en "Procesando" | Reiniciá la app: retoma sola desde donde quedó. |
