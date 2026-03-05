"""List available Gemini models using the new google-genai SDK."""
from google import genai

client = genai.Client(api_key="AIzaSyAV3bEXSdQcTbXnjom54U35LOjlsb5I170")

for m in client.models.list():
    if hasattr(m, 'name') and 'gemini' in m.name.lower():
        print(m.name)
