from fastapi import FastAPI

app = FastAPI(title="Smart Fitness AI Service", version="1.0.0")


@app.get("/health")
def health_check():
    return {"status": "ok", "service": "ai-service"}