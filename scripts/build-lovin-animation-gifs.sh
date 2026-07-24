#!/usr/bin/env bash

set -euo pipefail

if [[ $# -lt 1 || $# -gt 3 ]]; then
	echo "Usage: $0 CAPTURE_ID [SCREENSHOT_DIR] [OUTPUT_DIR]" >&2
	exit 2
fi

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd "$script_dir/.." && pwd)"
capture_id="$1"
screenshot_dir="${2:-$repo_root/../RimBridgeServer/artifacts/rimworld-steam-test-data/Screenshots}"
output_dir="${3:-$repo_root/artifacts/lovin-animation-review/$capture_id}"
frames_per_second=6
expected_frames=12

if ! command -v ffmpeg >/dev/null 2>&1; then
	echo "ffmpeg is required to build the animation GIFs." >&2
	exit 1
fi

if [[ ! -d "$screenshot_dir" ]]; then
	echo "Screenshot directory does not exist: $screenshot_dir" >&2
	exit 1
fi

if [[ -e "$output_dir" ]]; then
	echo "Output path already exists; use a new capture id or output path: $output_dir" >&2
	exit 1
fi

shopt -s nullglob
sources=("$screenshot_dir"/rrb_lovin_"$capture_id"_*__cell_rect.png)
if [[ ${#sources[@]} -eq 0 ]]; then
	echo "No screenshots matched capture id '$capture_id' in $screenshot_dir." >&2
	exit 1
fi

mkdir -p "$output_dir"
parsed_series=0

for source in "${sources[@]}"; do
	name="$(basename "$source")"
	stem="${name%__cell_rect.png}"
	rest="${stem#rrb_lovin_${capture_id}_}"
	rotation="${rest%%_*}"
	pose_and_frame="${rest#*_}"
	frame="${pose_and_frame##*_}"
	pose="${pose_and_frame%_${frame}}"

	if [[ ! "$frame" =~ ^[0-9][0-9]$ ]]; then
		echo "Could not parse two-digit frame number from $name." >&2
		exit 1
	fi

	series_dir="$output_dir/$rotation/$pose"
	mkdir -p "$series_dir/frames"
	cp "$source" "$series_dir/frames/frame_$frame.png"
	parsed_series=$((parsed_series + 1))
done

for source in "$screenshot_dir"/rrb_lovin_diagnostic_"$capture_id"_*__cell_rect.png; do
	if [[ ! -e "$source" ]]; then
		continue
	fi
	name="$(basename "$source")"
	stem="${name%__cell_rect.png}"
	rest="${stem#rrb_lovin_diagnostic_${capture_id}_}"
	rotation="${rest%%_*}"
	pose_and_frame="${rest#*_}"
	frame="${pose_and_frame##*_}"
	pose="${pose_and_frame%_${frame}}"

	if [[ ! "$frame" =~ ^[0-9][0-9]$ ]]; then
		echo "Could not parse two-digit diagnostic frame number from $name." >&2
		exit 1
	fi

	series_dir="$output_dir/$rotation/$pose"
	if [[ ! -d "$series_dir" ]]; then
		echo "Diagnostic frame has no ordinary animation series: $name" >&2
		exit 1
	fi
	mkdir -p "$series_dir/diagnostic-frames"
	cp "$source" "$series_dir/diagnostic-frames/frame_$frame.png"
done

for source in "$screenshot_dir"/rrb_lovin_"$capture_id"_*__head_motion.csv; do
	if [[ ! -e "$source" ]]; then
		continue
	fi
	name="$(basename "$source")"
	stem="${name%__head_motion.csv}"
	rest="${stem#rrb_lovin_${capture_id}_}"
	rotation="${rest%%_*}"
	pose="${rest#*_}"
	series_dir="$output_dir/$rotation/$pose"
	if [[ ! -d "$series_dir" ]]; then
		echo "Head-motion data has no ordinary animation series: $name" >&2
		exit 1
	fi
	cp "$source" "$series_dir/head-motion.csv"
done

{
	echo "# Rice Rice Baby lovin animation review"
	echo
	echo "- Capture id: \`$capture_id\`"
	echo "- Source cadence: $frames_per_second fps"
	echo "- Expected duration: 2 seconds"
	echo "- Frame crop: exact 2x2 occupied bed rectangle plus three cells on every side"
	echo "- The save was reloaded before every series by the capture tool."
	echo "- Pose facing pairs are physical bed slot zero then slot one; both preparation-call orders are captured as an invariance check."
	echo "- Every on-top series also has a same-tick diagnostic GIF with the upper head assembly at 50% alpha."
	echo "- Every series includes measured head matrices in \`head-motion.csv\`; \`head-motion-all.csv\` combines them."
	echo
	echo "Open \`index.html\` for the animated gallery."
} > "$output_dir/README.md"

{
	echo "<!doctype html>"
	echo "<html lang=\"en\"><head><meta charset=\"utf-8\">"
	echo "<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">"
	echo "<title>Rice Rice Baby lovin animation review — $capture_id</title>"
	echo "<style>"
	echo "body{margin:24px;background:#161616;color:#eee;font:15px -apple-system,BlinkMacSystemFont,sans-serif}"
	echo "h1{font-size:24px}h2{margin-top:36px;text-transform:capitalize}"
	echo ".note{color:#bbb;max-width:900px}.grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(680px,1fr));gap:18px}"
	echo "figure{margin:0;padding:12px;background:#242424;border:1px solid #444;border-radius:8px}"
	echo ".images{display:flex;flex-wrap:wrap;gap:8px}.images img{display:block;width:min(656px,100%);height:auto;image-rendering:auto;margin:auto}"
	echo "a{color:#9ecbff}"
	echo "figcaption{margin-top:10px;font-family:ui-monospace,SFMono-Regular,monospace;overflow-wrap:anywhere}"
	echo "</style></head><body>"
	echo "<h1>Rice Rice Baby lovin animation review</h1>"
	echo "<p class=\"note\">Each GIF is exactly 12 real rendered game frames at 6 fps. The crop includes the exact 2×2 bed plus three cells on every side, the game advanced 10 live normal-speed ticks between frames, and the save was reloaded before every pose/rotation/preparation-order series. Pose facing pairs are physical bed slot zero then slot one; both preparation-call orders are captured as an invariance check. On-top poses pair the ordinary GIF with a same-tick diagnostic whose upper head assembly is 50% transparent.</p>"
} > "$output_dir/index.html"

generated_series=0
combined_motion="$output_dir/head-motion-all.csv"
combined_motion_started=false
for rotation in north east south west; do
	rotation_dir="$output_dir/$rotation"
	if [[ ! -d "$rotation_dir" ]]; then
		continue
	fi

	echo "<h2>$rotation bed rotation</h2><div class=\"grid\">" >> "$output_dir/index.html"
	overview_frames="$rotation_dir/_overview_frames"
	mkdir -p "$overview_frames"
	overview_index=0
	: > "$rotation_dir/series-order.txt"

	for series_dir in "$rotation_dir"/*; do
		if [[ ! -d "$series_dir" || "$(basename "$series_dir")" == "_overview_frames" ]]; then
			continue
		fi

		pose="$(basename "$series_dir")"
		frame_total="$(find "$series_dir/frames" -type f -name 'frame_*.png' | wc -l | tr -d ' ')"
		if [[ "$frame_total" -ne "$expected_frames" ]]; then
			echo "Expected $expected_frames frames for $rotation/$pose, found $frame_total." >&2
			exit 1
		fi

		ffmpeg -hide_banner -loglevel error \
			-framerate "$frames_per_second" \
			-i "$series_dir/frames/frame_%02d.png" \
			-filter_complex "[0:v]split[gif_source][palette_source];[palette_source]palettegen=max_colors=256[palette];[gif_source][palette]paletteuse=dither=sierra2_4a" \
			-loop 0 \
			"$series_dir/animation.gif"

		ffmpeg -hide_banner -loglevel error \
			-framerate "$frames_per_second" \
			-i "$series_dir/frames/frame_%02d.png" \
			-vf "select='eq(n,0)+eq(n,3)+eq(n,6)+eq(n,9)',tile=4x1" \
			-frames:v 1 \
			"$series_dir/contact-sheet.png"

		diagnostic_html=""
		if [[ -d "$series_dir/diagnostic-frames" ]]; then
			diagnostic_total="$(find "$series_dir/diagnostic-frames" -type f -name 'frame_*.png' | wc -l | tr -d ' ')"
			if [[ "$diagnostic_total" -ne "$expected_frames" ]]; then
				echo "Expected $expected_frames diagnostic frames for $rotation/$pose, found $diagnostic_total." >&2
				exit 1
			fi
			ffmpeg -hide_banner -loglevel error \
				-framerate "$frames_per_second" \
				-i "$series_dir/diagnostic-frames/frame_%02d.png" \
				-filter_complex "[0:v]split[gif_source][palette_source];[palette_source]palettegen=max_colors=256[palette];[gif_source][palette]paletteuse=dither=sierra2_4a" \
				-loop 0 \
				"$series_dir/diagnostic-head-alpha50.gif"
			ffmpeg -hide_banner -loglevel error \
				-framerate "$frames_per_second" \
				-i "$series_dir/diagnostic-frames/frame_%02d.png" \
				-vf "select='eq(n,0)+eq(n,3)+eq(n,6)+eq(n,9)',tile=4x1" \
				-frames:v 1 \
				"$series_dir/diagnostic-contact-sheet.png"
			diagnostic_html="<img src=\"$rotation/$pose/diagnostic-head-alpha50.gif\" alt=\"$rotation $pose upper head at 50 percent alpha\">"
		fi

		data_html=""
		if [[ -f "$series_dir/head-motion.csv" ]]; then
			if [[ "$combined_motion_started" == false ]]; then
				cp "$series_dir/head-motion.csv" "$combined_motion"
				combined_motion_started=true
			else
				tail -n +2 "$series_dir/head-motion.csv" >> "$combined_motion"
			fi
			data_html=" · <a href=\"$rotation/$pose/head-motion.csv\">head-motion.csv</a>"
		fi

		overview_name="$(printf 'frame_%02d.png' "$overview_index")"
		cp "$series_dir/contact-sheet.png" "$overview_frames/$overview_name"
		printf '%02d %s\n' "$overview_index" "$pose" >> "$rotation_dir/series-order.txt"
		overview_index=$((overview_index + 1))

		echo "<figure><div class=\"images\"><img src=\"$rotation/$pose/animation.gif\" alt=\"$rotation $pose ordinary render\">$diagnostic_html</div><figcaption>$pose$data_html</figcaption></figure>" >> "$output_dir/index.html"
		generated_series=$((generated_series + 1))
	done

	echo "</div>" >> "$output_dir/index.html"

	if [[ "$overview_index" -gt 0 ]]; then
		ffmpeg -hide_banner -loglevel error \
			-framerate 1 \
			-i "$overview_frames/frame_%02d.png" \
			-vf "tile=1x${overview_index}:padding=4:margin=4:color=black" \
			-frames:v 1 \
			"$rotation_dir/overview.png"
	fi
done

if [[ "$generated_series" -eq 0 ]]; then
	echo "No north/east/south/west animation series were generated from $parsed_series parsed screenshots." >&2
	exit 1
fi

if [[ "$combined_motion_started" == false ]]; then
	echo "No head-motion CSV files were found for capture id '$capture_id'." >&2
	exit 1
fi

echo "</body></html>" >> "$output_dir/index.html"

absolute_output="$(cd "$output_dir" && pwd)"
echo "$absolute_output"
