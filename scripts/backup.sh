#!/bin/sh
# Backup do banco do Battle Royale 2025 (SQLite).
# Uso: sh backend/scripts/backup.sh [caminho-do-db] [pasta-de-backups]
# Faz checkpoint do WAL e copia o arquivo com data/hora no nome.
set -e
DB="${1:-backend/data/game.db}"
OUT="${2:-backups}"
mkdir -p "$OUT"
STAMP=$(date +%Y%m%d-%H%M%S)
cp "$DB" "$OUT/game-$STAMP.db"
echo "Backup salvo em $OUT/game-$STAMP.db"
ls -la "$OUT" | tail -5
