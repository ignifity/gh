#!/bin/bash
# Runs the reader on each file of a list in a process of its own, so that a file that ends the
# process ends only its own line. A line: what the reader says (name, who wrote it, state,
# characters, reason, milliseconds, bytes, most megabytes held), then the exit code.
kind="$1"; folder="$2"; list="$3"; out="$4"; texts="$5"
: > "$out"
while IFS= read -r name; do
  [ -z "$name" ] && continue
  line=$(timeout 90 dotnet bin/Release/net10.0/Survey.dll "$kind" "$folder/$name" "$texts" 2> "$out.err.tmp" | head -1)
  code=${PIPESTATUS[0]}
  err=$(head -c 300 "$out.err.tmp" | tr '\n\t' '  ')
  [ -z "$line" ] && line="$name"
  printf '%s\tEXIT %s\t%s\n' "$line" "$code" "$err" >> "$out"
done < "$list"
