from fastapi import APIRouter, Depends

from app.read_aloud import require_pronunciation_key
from app.schemas import SpeakingGradeRequest, SpeakingGradeResponse
from app.services import speaking_grade_service

router = APIRouter(prefix="/v1/speaking")


@router.post("/grade", response_model=SpeakingGradeResponse, dependencies=[Depends(require_pronunciation_key)])
async def speaking_grade(req: SpeakingGradeRequest):
    return await speaking_grade_service.grade_speaking(req)
