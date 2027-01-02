# Saves the board square of every second video frame as <milliseconds>.jpg.
# Usage: python extract.py video.mp4 out_folder x y size
import av, os, sys

video, out = sys.argv[1], sys.argv[2]
x, y, size = map(int, sys.argv[3:6])
os.makedirs(out, exist_ok=True)
container = av.open(video)
stream = container.streams.video[0]
stream.thread_type = "AUTO"
for i, frame in enumerate(container.decode(stream)):
    if i % 2 == 0:
        board = frame.to_image().crop((x, y, x + size, y + size))
        board.save(os.path.join(out, "%07d.jpg" % round(frame.time * 1000)), quality=93)
