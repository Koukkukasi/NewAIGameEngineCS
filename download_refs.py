import requests
import os

ARTIFACTS_DIR = r"C:\Users\ilmiv\.gemini\antigravity\brain\55130364-0c1e-4d22-9bfb-7ece62d9926d"

IMAGES = {
    "ref_tiger.png": "https://upload.wikimedia.org/wikipedia/commons/e/e0/Tiger_Side_View_Left.png",
    "ref_panther.jpg": "https://upload.wikimedia.org/wikipedia/commons/e/e9/Panther_g_axb01.jpg",
    "ref_t34.jpg": "https://upload.wikimedia.org/wikipedia/commons/9/91/Museum_of_the_Revolution_T34_Tank.jpg",
    "ref_sherman.jpg": "https://upload.wikimedia.org/wikipedia/commons/4/4b/M4A4_Sherman_Tank.jpg"
}

def download_image(name, url):
    try:
        print(f"Downloading {name}...")
        response = requests.get(url, timeout=10)
        if response.status_code == 200:
            path = os.path.join(ARTIFACTS_DIR, name)
            with open(path, 'wb') as f:
                f.write(response.content)
            print(f"Saved to {path}")
        else:
            print(f"Failed to download {name}: Status {response.status_code}")
    except Exception as e:
        print(f"Error downloading {name}: {e}")

if __name__ == "__main__":
    for name, url in IMAGES.items():
        download_image(name, url)
