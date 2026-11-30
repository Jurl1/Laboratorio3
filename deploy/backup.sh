#!/usr/bin/env bash
# Backup de la base con mysqldump (servicio "backup" en docker-compose.yml).
#   Sin argumentos: uno por día, para siempre (así corre el contenedor).
#   "once": uno solo y termina (backup manual: docker compose ... exec backup bash /backup.sh once).
# La contraseña llega en MYSQL_PWD (no aparece en la línea de comandos).
set -euo pipefail

backup_once() {
  local file="/backups/${MYSQL_DATABASE}-$(date +%Y%m%d-%H%M%S).sql.gz"
  if mysqldump -h db -u "$MYSQL_USER" --single-transaction --no-tablespaces --routines --triggers \
       "$MYSQL_DATABASE" | gzip > "$file.tmp"; then
    mv "$file.tmp" "$file"
    mkdir -p /backups/last
    cp "$file" "/backups/last/${MYSQL_DATABASE}-latest.sql.gz"
    echo "Backup OK: $file ($(du -h "$file" | cut -f1))"
  else
    rm -f "$file.tmp"
    echo "Backup FALLÓ" >&2
    return 1
  fi
  find /backups -maxdepth 1 -name "*.sql.gz" -mtime +"${BACKUP_KEEP_DAYS:-14}" -delete
}

if [[ "${1:-}" == "once" ]]; then
  backup_once
  exit
fi

# Espera a que la base acepte conexiones y hace el primero enseguida.
until mysqladmin ping -h db -u "$MYSQL_USER" --silent; do sleep 5; done
while true; do
  backup_once || true
  sleep 86400
done
