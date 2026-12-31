#!/usr/bin/bash
# Puts small copies of the pictures and the ends of the logs into the log of the run.
cd "$1" || exit 0
find . -name '*.txt' -o -name '*.log' | sort | while read -r f; do
    n=60; [[ $f == *journal* ]] && n=400
    echo "::group::$f"; tail -n $n "$f" | tr -d '\0' | cut -c1-240; echo "::endgroup::"
done
find . -name '*.png' | sort | while read -r f; do
    echo "::group::picture $f"
    ffmpeg -nostdin -v error -y -i "$f" -vf scale=800:-2 -q:v 6 /tmp/small.jpg && base64 -w 4000 /tmp/small.jpg | sed 's/^/JPG:/'
    echo "::endgroup::"
done
