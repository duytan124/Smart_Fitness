<script setup lang="ts">
import {
  AlertTriangle,
  CheckCircle2,
  ClipboardList,
  FileUp,
  Loader2,
  Plus,
  RefreshCw,
  Send,
  Sparkles,
  Trash2,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import { UiAlert, UiBadge, UiButton, UiCard, UiInput } from '@/components/ui'
import { formatDateTimeVi } from '@/platform/format'
import { ApiError } from '@/services/api'
import { listExercisesApi, type ExerciseDto } from '@/services/exerciseApi'
import {
  createWorkoutPlanApi,
  extractWorkoutDraftApi,
  getConfidenceBadgeVariant,
  getExtractQuotaApi,
  getWorkoutSourceLabel,
  getWorkoutStatusLabel,
  listWorkoutMembersApi,
  listWorkoutPlansApi,
  MAX_EXTRACT_FILE_BYTES,
  publishWorkoutPlanApi,
  updateWorkoutPlanApi,
  type WorkoutMemberOptionDto,
  type WorkoutPlanDto,
  type WorkoutPlanItemInput,
  type WorkoutPlanSource,
  type WorkoutQuotaDto,
} from '@/services/workoutApi'

type EditorMode = 'manual' | 'ai-extract'

interface EditableItemRow {
  localKey: string
  dayIndex: number
  orderIndex: number
  exerciseId: string
  displayName: string
  sets: number
  reps: string
  restSeconds: number
  note: string
  confidence: number | null
  matchedExerciseName: string | null
}

let rowCounter = 1
function nextRowKey(): string {
  rowCounter += 1
  return `row-${rowCounter}`
}

function createEmptyRow(dayIndex = 1, orderIndex = 1): EditableItemRow {
  return {
    localKey: nextRowKey(),
    dayIndex,
    orderIndex,
    exerciseId: '',
    displayName: '',
    sets: 3,
    reps: '10',
    restSeconds: 60,
    note: '',
    confidence: null,
    matchedExerciseName: null,
  }
}

const route = useRoute()
const loadingInit = ref(false)
const saving = ref(false)
const extracting = ref(false)
const feedbackError = ref('')
const feedbackSuccess = ref('')

const members = ref<WorkoutMemberOptionDto[]>([])
const exercises = ref<ExerciseDto[]>([])
const plans = ref<WorkoutPlanDto[]>([])
const quota = ref<WorkoutQuotaDto>({
  usageDate: '',
  dailyLimit: 10,
  usedToday: 0,
  remainingToday: 10,
})

const selectedMemberId = ref('')
const mode = ref<EditorMode>('manual')
const editingPlanId = ref<string | null>(null)
const editingPlanStatus = ref<'Draft' | 'Published' | null>(null)
const editingPlanSource = ref<WorkoutPlanSource>('PtManual')

// Manual form state
const manualTitle = ref('')
const manualDescription = ref('')
const manualRows = ref<EditableItemRow[]>([createEmptyRow(1, 1)])
const manualReviewedConfirmed = ref(false)

// AI Extract state
const selectedFile = ref<File | null>(null)
const fileInputRef = ref<HTMLInputElement | null>(null)
const extractFileName = ref('')
const aiTitle = ref('')
const aiDescription = ref('')
const aiRows = ref<EditableItemRow[]>([])
const aiReviewedConfirmed = ref(false)

const selectedMember = computed<WorkoutMemberOptionDto | null>(
  () => members.value.find((m) => m.id === selectedMemberId.value) ?? null,
)

const filteredPlans = computed<WorkoutPlanDto[]>(() => {
  if (!selectedMemberId.value) return plans.value
  return plans.value.filter((p) => p.memberId === selectedMemberId.value)
})

const quotaExhausted = computed(() => quota.value.remainingToday <= 0)

const canPublishManual = computed(() => {
  if (!selectedMemberId.value || !manualTitle.value.trim() || manualRows.value.length === 0) {
    return false
  }
  if (editingPlanSource.value === 'PtAiExtract' && !manualReviewedConfirmed.value) {
    return false
  }
  return true
})

const canPublishAi = computed(
  () =>
    Boolean(selectedMemberId.value) &&
    Boolean(aiTitle.value.trim()) &&
    aiRows.value.length > 0 &&
    aiReviewedConfirmed.value,
)

const canSaveAiDraft = computed(
  () =>
    Boolean(selectedMemberId.value) &&
    Boolean(aiTitle.value.trim()) &&
    aiRows.value.length > 0,
)

function extractErrorMessage(error: unknown, fallback: string): string {
  if (error instanceof ApiError) return error.message
  if (error instanceof Error && error.message) return error.message
  return fallback
}

function clearFeedback(): void {
  feedbackError.value = ''
  feedbackSuccess.value = ''
}

async function loadInitialData(): Promise<void> {
  loadingInit.value = true
  clearFeedback()
  try {
    const [memberList, exerciseList, planList, quotaInfo] = await Promise.all([
      listWorkoutMembersApi(),
      listExercisesApi(),
      listWorkoutPlansApi(),
      getExtractQuotaApi(),
    ])
    members.value = memberList
    exercises.value = exerciseList
    plans.value = planList
    quota.value = quotaInfo
    const queryMemberId =
      typeof route.query.memberId === 'string' ? route.query.memberId : ''
    if (queryMemberId && memberList.some((m) => m.id === queryMemberId)) {
      selectedMemberId.value = queryMemberId
    } else if (!selectedMemberId.value && memberList.length > 0) {
      selectedMemberId.value = memberList[0].id
    }
  } catch (error) {
    feedbackError.value = extractErrorMessage(error, 'Không thể tải dữ liệu giáo án.')
  } finally {
    loadingInit.value = false
  }
}

async function refreshPlans(): Promise<void> {
  try {
    const [planList, quotaInfo] = await Promise.all([
      listWorkoutPlansApi(),
      getExtractQuotaApi(),
    ])
    plans.value = planList
    quota.value = quotaInfo
  } catch (error) {
    feedbackError.value = extractErrorMessage(error, 'Không thể làm mới danh sách giáo án.')
  }
}

function resetManualForm(): void {
  editingPlanId.value = null
  editingPlanStatus.value = null
  editingPlanSource.value = 'PtManual'
  manualTitle.value = ''
  manualDescription.value = ''
  manualRows.value = [createEmptyRow(1, 1)]
  manualReviewedConfirmed.value = false
}

function loadPlanIntoManualEditor(plan: WorkoutPlanDto): void {
  clearFeedback()
  mode.value = 'manual'
  selectedMemberId.value = plan.memberId
  editingPlanId.value = plan.id
  editingPlanStatus.value = plan.status === 'Published' ? 'Published' : 'Draft'
  editingPlanSource.value = plan.source === 'PtAiExtract' ? 'PtAiExtract' : 'PtManual'
  manualTitle.value = plan.title
  manualDescription.value = plan.description ?? ''
  manualReviewedConfirmed.value = plan.reviewedByPt
  manualRows.value =
    plan.items.length > 0
      ? plan.items.map((item) => ({
          localKey: nextRowKey(),
          dayIndex: item.dayIndex,
          orderIndex: item.orderIndex,
          exerciseId: item.exerciseId ?? '',
          displayName: item.displayName,
          sets: item.sets,
          reps: item.reps,
          restSeconds: item.restSeconds,
          note: item.note ?? '',
          confidence: null,
          matchedExerciseName: item.exerciseName,
        }))
      : [createEmptyRow(1, 1)]
}

function onExerciseSelectChange(row: EditableItemRow, exerciseId: string): void {
  row.exerciseId = exerciseId
  if (!exerciseId) return
  const matched = exercises.value.find((e) => e.id === exerciseId)
  if (matched) {
    row.displayName = matched.name
    row.matchedExerciseName = matched.name
  }
}

function addManualRow(): void {
  const lastDay =
    manualRows.value.length > 0 ? manualRows.value[manualRows.value.length - 1].dayIndex : 1
  const nextOrder = manualRows.value.filter((r) => r.dayIndex === lastDay).length + 1
  manualRows.value.push(createEmptyRow(lastDay, nextOrder))
}

function addManualDay(): void {
  const maxDay = manualRows.value.reduce((max, r) => Math.max(max, r.dayIndex), 0)
  manualRows.value.push(createEmptyRow(maxDay + 1, 1))
}

function removeManualRow(index: number): void {
  manualRows.value.splice(index, 1)
}

function addAiRow(): void {
  const lastDay = aiRows.value.length > 0 ? aiRows.value[aiRows.value.length - 1].dayIndex : 1
  const nextOrder = aiRows.value.filter((r) => r.dayIndex === lastDay).length + 1
  aiRows.value.push(createEmptyRow(lastDay, nextOrder))
}

function removeAiRow(index: number): void {
  aiRows.value.splice(index, 1)
}

function toItemInputs(rows: EditableItemRow[]): WorkoutPlanItemInput[] {
  const counters = new Map<number, number>()
  return rows.map((row) => {
    const day = Math.max(1, Number(row.dayIndex) || 1)
    const order = (counters.get(day) ?? 0) + 1
    counters.set(day, order)
    return {
      dayIndex: day,
      orderIndex: order,
      exerciseId: row.exerciseId || null,
      displayName: row.displayName.trim(),
      sets: Math.max(1, Number(row.sets) || 1),
      reps: row.reps.trim() || '10',
      restSeconds: Math.max(0, Number(row.restSeconds) || 0),
      note: row.note.trim() || null,
    }
  })
}

function validateRows(rows: EditableItemRow[]): string | null {
  for (let i = 0; i < rows.length; i += 1) {
    const row = rows[i]
    if (!row.displayName.trim()) {
      return `Vui lòng nhập tên bài tập ở dòng ${i + 1}.`
    }
    if (!row.reps.trim()) {
      return `Vui lòng nhập số lần lặp (Reps) ở dòng ${i + 1}.`
    }
    if (Number(row.dayIndex) < 1) {
      return `Ngày tập ở dòng ${i + 1} phải lớn hơn hoặc bằng 1.`
    }
    if (Number(row.sets) < 1) {
      return `Số hiệp ở dòng ${i + 1} phải lớn hơn hoặc bằng 1.`
    }
    if (Number(row.restSeconds) < 0) {
      return `Thời gian nghỉ ở dòng ${i + 1} không được âm.`
    }
  }
  return null
}

async function saveManualPlan(publish: boolean): Promise<void> {
  clearFeedback()
  if (!selectedMemberId.value) {
    feedbackError.value = 'Vui lòng chọn hội viên trước khi lưu giáo án.'
    return
  }
  if (!manualTitle.value.trim()) {
    feedbackError.value = 'Vui lòng nhập tiêu đề giáo án.'
    return
  }
  if (publish && manualRows.value.length === 0) {
    feedbackError.value = 'Giáo án xuất bản cần ít nhất một bài tập.'
    return
  }
  const validationError = validateRows(manualRows.value)
  if (validationError) {
    feedbackError.value = validationError
    return
  }
  if (publish && editingPlanSource.value === 'PtAiExtract' && !manualReviewedConfirmed.value) {
    feedbackError.value =
      'Huấn luyện viên bắt buộc rà soát và xác nhận bản bóc tách AI trước khi lưu chính thức.'
    return
  }

  saving.value = true
  try {
    const items = toItemInputs(manualRows.value)
    if (editingPlanId.value) {
      await updateWorkoutPlanApi(editingPlanId.value, {
        title: manualTitle.value,
        description: manualDescription.value || null,
        reviewedByPt:
          editingPlanSource.value === 'PtAiExtract' ? manualReviewedConfirmed.value : true,
        items,
      })
      if (publish && editingPlanStatus.value !== 'Published') {
        await publishWorkoutPlanApi(
          editingPlanId.value,
          editingPlanSource.value === 'PtAiExtract' ? manualReviewedConfirmed.value : true,
        )
        feedbackSuccess.value = 'Đã cập nhật và xuất bản giáo án chính thức cho hội viên.'
      } else {
        feedbackSuccess.value = 'Đã lưu thay đổi giáo án.'
      }
    } else {
      await createWorkoutPlanApi({
        memberId: selectedMemberId.value,
        title: manualTitle.value,
        description: manualDescription.value || null,
        source: 'PtManual',
        publish,
        reviewedByPt: true,
        items,
      })
      feedbackSuccess.value = publish
        ? 'Đã tạo và xuất bản giáo án thủ công làm lộ trình mặc định cho hội viên.'
        : 'Đã lưu bản nháp giáo án thủ công.'
      resetManualForm()
    }
    await refreshPlans()
  } catch (error) {
    feedbackError.value = extractErrorMessage(error, 'Không thể lưu giáo án.')
  } finally {
    saving.value = false
  }
}

async function quickPublishPlan(plan: WorkoutPlanDto): Promise<void> {
  clearFeedback()
  if (plan.source === 'PtAiExtract') {
    loadPlanIntoManualEditor(plan)
    feedbackError.value =
      'Giáo án từ AI cần PT tích chọn xác nhận đã rà soát kỹ từng bài tập trước khi xuất bản.'
    return
  }
  saving.value = true
  try {
    await publishWorkoutPlanApi(plan.id, true)
    feedbackSuccess.value = `Đã xuất bản giáo án "${plan.title}" làm lộ trình chính.`
    await refreshPlans()
  } catch (error) {
    feedbackError.value = extractErrorMessage(error, 'Không thể xuất bản giáo án.')
  } finally {
    saving.value = false
  }
}

function handleFileChange(event: Event): void {
  clearFeedback()
  const input = event.target as HTMLInputElement
  const file = input.files?.[0] ?? null
  if (!file) {
    selectedFile.value = null
    return
  }
  const lower = file.name.toLowerCase()
  if (!lower.endsWith('.docx') && !lower.endsWith('.pdf')) {
    feedbackError.value = 'Chỉ hỗ trợ tệp giáo án định dạng .docx hoặc .pdf.'
    selectedFile.value = null
    input.value = ''
    return
  }
  if (file.size === 0) {
    feedbackError.value = 'Tệp giáo án bị rỗng. Vui lòng chọn tệp hợp lệ.'
    selectedFile.value = null
    input.value = ''
    return
  }
  if (file.size > MAX_EXTRACT_FILE_BYTES) {
    feedbackError.value = 'Dung lượng tệp vượt quá giới hạn tối đa 10 MB.'
    selectedFile.value = null
    input.value = ''
    return
  }
  selectedFile.value = file
}

async function runAiExtraction(): Promise<void> {
  clearFeedback()
  if (!selectedFile.value) {
    feedbackError.value = 'Vui lòng chọn tệp .docx hoặc .pdf trước khi bóc tách.'
    return
  }
  if (quotaExhausted.value) {
    feedbackError.value = `Bạn đã đạt giới hạn ${quota.value.dailyLimit} lượt bóc tách giáo án hôm nay.`
    return
  }

  extracting.value = true
  try {
    const result = await extractWorkoutDraftApi(selectedFile.value)
    extractFileName.value = result.filename
    quota.value = {
      usageDate: quota.value.usageDate,
      dailyLimit: result.dailyLimit,
      usedToday: result.usedQuotaToday,
      remainingToday: result.remainingQuotaToday,
    }
    const baseName = result.filename.replace(/\.(docx|pdf)$/i, '')
    aiTitle.value = `Giáo án bóc tách - ${baseName}`
    aiDescription.value = `Trích xuất từ tệp ${result.filename} (${result.totalItems} bài tập).`
    aiReviewedConfirmed.value = false
    aiRows.value = result.items.map((item) => ({
      localKey: nextRowKey(),
      dayIndex: item.dayIndex,
      orderIndex: item.orderIndex,
      exerciseId: item.matchedExerciseId ?? '',
      displayName: item.matchedExerciseName || item.rawName,
      sets: item.sets,
      reps: item.reps,
      restSeconds: item.restSeconds,
      note: item.note ?? '',
      confidence: item.confidence,
      matchedExerciseName: item.matchedExerciseName,
    }))
    if (result.items.length === 0) {
      feedbackError.value =
        'Không phát hiện được dòng bài tập nào trong tệp. Bạn có thể thêm bài tập thủ công vào bảng bên dưới.'
    } else {
      feedbackSuccess.value = `Đã bóc tách ${result.totalItems} bài tập từ "${result.filename}". Vui lòng rà soát kỹ từng dòng trước khi lưu chính thức.`
    }
  } catch (error) {
    feedbackError.value = extractErrorMessage(
      error,
      'Không thể bóc tách giáo án từ tệp. Vui lòng thử lại hoặc chuyển sang nhập thủ công.',
    )
  } finally {
    extracting.value = false
  }
}

async function saveAiPlan(publish: boolean): Promise<void> {
  clearFeedback()
  if (!selectedMemberId.value) {
    feedbackError.value = 'Vui lòng chọn hội viên trước khi lưu giáo án.'
    return
  }
  if (!aiTitle.value.trim()) {
    feedbackError.value = 'Vui lòng nhập tiêu đề giáo án.'
    return
  }
  if (aiRows.value.length === 0) {
    feedbackError.value = 'Vui lòng bóc tách hoặc thêm ít nhất một bài tập.'
    return
  }
  const validationError = validateRows(aiRows.value)
  if (validationError) {
    feedbackError.value = validationError
    return
  }
  if (publish && !aiReviewedConfirmed.value) {
    feedbackError.value =
      'Huấn luyện viên bắt buộc rà soát và xác nhận bản bóc tách AI trước khi lưu chính thức.'
    return
  }

  saving.value = true
  try {
    await createWorkoutPlanApi({
      memberId: selectedMemberId.value,
      title: aiTitle.value,
      description: aiDescription.value || null,
      source: 'PtAiExtract',
      publish,
      reviewedByPt: aiReviewedConfirmed.value,
      items: toItemInputs(aiRows.value),
    })
    feedbackSuccess.value = publish
      ? 'Đã xuất bản giáo án bóc tách AI sau khi PT rà soát.'
      : 'Đã lưu bản nháp giáo án AI để rà soát tiếp.'
    aiRows.value = []
    aiTitle.value = ''
    aiDescription.value = ''
    aiReviewedConfirmed.value = false
    selectedFile.value = null
    extractFileName.value = ''
    if (fileInputRef.value) {
      fileInputRef.value.value = ''
    }
    await refreshPlans()
  } catch (error) {
    feedbackError.value = extractErrorMessage(error, 'Không thể lưu giáo án AI.')
  } finally {
    saving.value = false
  }
}

onMounted(() => {
  void loadInitialData()
})
</script>

<template>
  <div class="space-y-6">
    <!-- Top Info Banner (BR-05) -->
    <UiAlert variant="info" title="Giáo án PT là lộ trình mặc định chính (BR-05)">
      Giáo án do Huấn luyện viên biên soạn hoặc duyệt sau khi bóc tách AI luôn là lộ trình chính thức
      của hội viên. Mọi gợi ý lộ trình tự động từ AI ở M7 chỉ đóng vai trò tham khảo và không bao
      giờ ghi đè giáo án của PT.
    </UiAlert>

    <UiAlert v-if="feedbackError" variant="destructive" title="Thông báo lỗi">
      {{ feedbackError }}
    </UiAlert>

    <UiAlert v-if="feedbackSuccess" variant="success" title="Thành công">
      {{ feedbackSuccess }}
    </UiAlert>

    <!-- Member Selector & Mode Tabs -->
    <UiCard>
      <div class="flex flex-col gap-4 md:flex-row md:items-end md:justify-between">
        <div class="min-w-0 flex-1 space-y-1.5">
          <label for="member-select" class="block text-sm font-semibold text-slate-800">
            Hội viên áp dụng giáo án
          </label>
          <select
            id="member-select"
            v-model="selectedMemberId"
            class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm text-slate-900 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-emerald-600/25"
            :disabled="loadingInit"
          >
            <option value="">-- Chọn hội viên --</option>
            <option v-for="member in members" :key="member.id" :value="member.id">
              {{ member.fullName }}
              {{
                member.hasActiveInjuryAlert
                  ? member.activeInjuryLabels?.length
                    ? ` (⚠ ${member.activeInjuryLabels.join(', ')})`
                    : ' (⚠ Có chấn thương đang hoạt động)'
                  : ''
              }}
            </option>
          </select>
          <p v-if="!loadingInit && members.length === 0" class="text-xs text-slate-500">
            Chưa có hội viên nào được phân công hoặc đặt lịch với bạn.
          </p>
        </div>

        <div class="flex flex-wrap items-center gap-2">
          <UiBadge :variant="quotaExhausted ? 'destructive' : 'secondary'">
            Lượt AI hôm nay: {{ quota.remainingToday }}/{{ quota.dailyLimit }}
          </UiBadge>
          <UiButton variant="outline" size="sm" :disabled="loadingInit" @click="refreshPlans">
            <RefreshCw class="h-4 w-4" aria-hidden="true" />
            <span>Làm mới</span>
          </UiButton>
        </div>
      </div>

      <!-- Injury Warning Banner (BR-25) -->
      <div v-if="selectedMember?.hasActiveInjuryAlert" class="mt-4">
        <UiAlert variant="destructive" title="Cảnh báo chấn thương đang hoạt động (BR-25)">
          <div class="flex items-start gap-2">
            <AlertTriangle class="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
            <span>
              Hội viên <strong>{{ selectedMember.fullName }}</strong> đang có cảnh báo chấn thương
              <template v-if="selectedMember.activeInjuryLabels?.length">
                (<strong>{{ selectedMember.activeInjuryLabels.join(', ') }}</strong>)
              </template>
              trong hồ sơ sức khỏe. Vui lòng kiểm tra kỹ bài tập chống chỉ định trước khi xuất bản.
            </span>
          </div>
        </UiAlert>
      </div>

      <!-- Mode Switcher -->
      <div class="mt-5 flex flex-wrap gap-2 border-t border-slate-100 pt-4">
        <UiButton
          :variant="mode === 'manual' ? 'default' : 'outline'"
          size="sm"
          @click="mode = 'manual'"
        >
          <ClipboardList class="h-4 w-4" aria-hidden="true" />
          <span>Soạn giáo án thủ công</span>
        </UiButton>
        <UiButton
          :variant="mode === 'ai-extract' ? 'default' : 'outline'"
          size="sm"
          @click="mode = 'ai-extract'"
        >
          <Sparkles class="h-4 w-4" aria-hidden="true" />
          <span>Bóc tách AI (.docx / .pdf)</span>
        </UiButton>
      </div>
    </UiCard>

    <!-- Mode 1: Manual Workout Plan Builder -->
    <UiCard v-if="mode === 'manual'">
      <template #header>
        <div class="flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 class="text-base font-bold text-slate-900">
              {{ editingPlanId ? 'Chỉnh sửa giáo án' : 'Tạo giáo án thủ công mới' }}
            </h2>
            <p class="text-xs text-slate-500">
              Chọn bài tập từ thư viện chuẩn hoặc nhập tên tùy chỉnh kèm số hiệp, số lần lặp và
              thời gian nghỉ.
            </p>
          </div>
          <div class="flex items-center gap-2">
            <UiBadge v-if="editingPlanId" variant="outline">
              {{ getWorkoutSourceLabel(editingPlanSource) }}
            </UiBadge>
            <UiButton v-if="editingPlanId" variant="ghost" size="sm" @click="resetManualForm">
              Tạo mới
            </UiButton>
          </div>
        </div>
      </template>

      <div class="space-y-4">
        <div class="grid gap-4 md:grid-cols-2">
          <div class="space-y-1.5">
            <label for="manual-title" class="block text-sm font-medium text-slate-800">
              Tiêu đề giáo án *
            </label>
            <UiInput
              id="manual-title"
              v-model="manualTitle"
              placeholder="Ví dụ: Giáo án tăng cơ tuần 1–4"
            />
          </div>
          <div class="space-y-1.5">
            <label for="manual-desc" class="block text-sm font-medium text-slate-800">
              Mô tả / Ghi chú tổng quan
            </label>
            <UiInput
              id="manual-desc"
              v-model="manualDescription"
              placeholder="Ví dụ: Tập 3 buổi/tuần, khởi động 10 phút"
            />
          </div>
        </div>

        <div class="flex flex-wrap items-center justify-between gap-2">
          <h3 class="text-sm font-semibold text-slate-900">
            Danh sách bài tập ({{ manualRows.length }})
          </h3>
          <div class="flex flex-wrap gap-2">
            <UiButton variant="outline" size="sm" @click="addManualDay">
              <Plus class="h-4 w-4" aria-hidden="true" />
              <span>Thêm ngày mới</span>
            </UiButton>
            <UiButton variant="outline" size="sm" @click="addManualRow">
              <Plus class="h-4 w-4" aria-hidden="true" />
              <span>Thêm bài tập</span>
            </UiButton>
          </div>
        </div>

        <div class="overflow-x-auto rounded-xl border border-slate-200">
          <table class="w-full min-w-[780px] border-collapse text-left text-sm">
            <thead class="bg-slate-50 text-xs font-semibold uppercase tracking-wide text-slate-600">
              <tr>
                <th class="px-3 py-2.5">Ngày</th>
                <th class="px-3 py-2.5">Thư viện bài tập</th>
                <th class="px-3 py-2.5">Tên hiển thị *</th>
                <th class="px-3 py-2.5">Hiệp</th>
                <th class="px-3 py-2.5">Lần lặp *</th>
                <th class="px-3 py-2.5">Nghỉ (giây)</th>
                <th class="px-3 py-2.5">Ghi chú</th>
                <th class="px-3 py-2.5 text-center">Xóa</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-slate-100 bg-white">
              <tr v-for="(row, index) in manualRows" :key="row.localKey">
                <td class="w-20 px-2 py-2">
                  <UiInput v-model.number="row.dayIndex" type="number" class="min-h-9 px-2" />
                </td>
                <td class="w-48 px-2 py-2">
                  <select
                    :value="row.exerciseId"
                    class="flex h-9 w-full rounded-lg border border-slate-300 bg-white px-2 text-xs text-slate-900"
                    @change="
                      onExerciseSelectChange(row, ($event.target as HTMLSelectElement).value)
                    "
                  >
                    <option value="">-- Nhập tự do --</option>
                    <option v-for="ex in exercises" :key="ex.id" :value="ex.id">
                      {{ ex.name }}
                    </option>
                  </select>
                </td>
                <td class="min-w-44 px-2 py-2">
                  <UiInput
                    v-model="row.displayName"
                    placeholder="Tên bài tập"
                    class="min-h-9 px-2"
                  />
                </td>
                <td class="w-20 px-2 py-2">
                  <UiInput v-model.number="row.sets" type="number" class="min-h-9 px-2" />
                </td>
                <td class="w-24 px-2 py-2">
                  <UiInput v-model="row.reps" placeholder="8-10" class="min-h-9 px-2" />
                </td>
                <td class="w-24 px-2 py-2">
                  <UiInput v-model.number="row.restSeconds" type="number" class="min-h-9 px-2" />
                </td>
                <td class="min-w-36 px-2 py-2">
                  <UiInput v-model="row.note" placeholder="Lưu ý kỹ thuật" class="min-h-9 px-2" />
                </td>
                <td class="w-14 px-2 py-2 text-center">
                  <UiButton
                    variant="ghost"
                    size="icon"
                    class="h-9 w-9 text-red-600 hover:bg-red-50 hover:text-red-700"
                    aria-label="Xóa dòng bài tập"
                    @click="removeManualRow(index)"
                  >
                    <Trash2 class="h-4 w-4" aria-hidden="true" />
                  </UiButton>
                </td>
              </tr>
              <tr v-if="manualRows.length === 0">
                <td colspan="8" class="px-4 py-6 text-center text-sm text-slate-500">
                  Chưa có bài tập nào. Bấm "Thêm bài tập" để bắt đầu soạn giáo án.
                </td>
              </tr>
            </tbody>
          </table>
        </div>

        <!-- Mandatory Review Checkbox if editing an AI-extracted plan -->
        <label
          v-if="editingPlanSource === 'PtAiExtract'"
          class="flex cursor-pointer items-start gap-3 rounded-xl border border-amber-200 bg-amber-50 p-3.5 text-sm text-amber-950"
        >
          <input
            v-model="manualReviewedConfirmed"
            type="checkbox"
            class="mt-0.5 h-4 w-4 rounded border-amber-400 text-emerald-600 focus:ring-emerald-600"
          />
          <span>
            <strong>Tôi đã rà soát kỹ từng bài tập trước khi lưu</strong> (bắt buộc đối với giáo án
            trích xuất từ AI).
          </span>
        </label>

        <div class="flex flex-wrap justify-end gap-3 pt-2">
          <UiButton variant="outline" :disabled="saving" @click="saveManualPlan(false)">
            Lưu bản nháp
          </UiButton>
          <UiButton :disabled="saving || !canPublishManual" @click="saveManualPlan(true)">
            <Loader2 v-if="saving" class="h-4 w-4 animate-spin" aria-hidden="true" />
            <Send v-else class="h-4 w-4" aria-hidden="true" />
            <span>{{ editingPlanStatus === 'Published' ? 'Cập nhật giáo án' : 'Xuất bản chính thức' }}</span>
          </UiButton>
        </div>
      </div>
    </UiCard>

    <!-- Mode 2: AI DOCX/PDF Extraction -->
    <UiCard v-else>
      <template #header>
        <div class="flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 class="text-base font-bold text-slate-900">Bóc tách giáo án từ tệp .docx / .pdf</h2>
            <p class="text-xs text-slate-500">
              Hỗ trợ tệp tối đa 10 MB, giới hạn {{ quota.dailyLimit }} lượt/ngày/PT, thời gian chờ
              tối đa 20 giây. Kết quả luôn ở dạng bản nháp để PT rà soát trước khi lưu chính thức.
            </p>
          </div>
          <UiBadge :variant="quotaExhausted ? 'destructive' : 'success'">
            Còn {{ quota.remainingToday }}/{{ quota.dailyLimit }} lượt
          </UiBadge>
        </div>
      </template>

      <div class="space-y-5">
        <!-- Uploader -->
        <div
          class="flex flex-col gap-3 rounded-xl border border-dashed border-slate-300 bg-slate-50 p-4 sm:flex-row sm:items-center sm:justify-between"
        >
          <div class="min-w-0 space-y-1">
            <label for="extract-file" class="block text-sm font-semibold text-slate-800">
              Chọn tệp giáo án (.docx hoặc .pdf, tối đa 10 MB)
            </label>
            <input
              id="extract-file"
              ref="fileInputRef"
              type="file"
              accept=".docx,.pdf,application/pdf,application/vnd.openxmlformats-officedocument.wordprocessingml.document"
              class="block w-full text-sm text-slate-700 file:mr-3 file:cursor-pointer file:rounded-lg file:border-0 file:bg-slate-900 file:px-3 file:py-2 file:text-xs file:font-semibold file:text-white hover:file:bg-slate-800"
              :disabled="extracting || quotaExhausted"
              @change="handleFileChange"
            />
            <p v-if="selectedFile" class="text-xs text-slate-600">
              Đã chọn: <strong>{{ selectedFile.name }}</strong> ({{
                (selectedFile.size / 1024).toFixed(1)
              }}
              KB)
            </p>
          </div>
          <UiButton
            :disabled="extracting || !selectedFile || quotaExhausted"
            @click="runAiExtraction"
          >
            <Loader2 v-if="extracting" class="h-4 w-4 animate-spin" aria-hidden="true" />
            <FileUp v-else class="h-4 w-4" aria-hidden="true" />
            <span>{{ extracting ? 'Đang bóc tách (tối đa 20s)...' : 'Bóc tách bản nháp' }}</span>
          </UiButton>
        </div>

        <!-- Review & Edit Table -->
        <div v-if="extractFileName || aiRows.length > 0" class="space-y-4">
          <div class="grid gap-4 md:grid-cols-2">
            <div class="space-y-1.5">
              <label for="ai-title" class="block text-sm font-medium text-slate-800">
                Tiêu đề giáo án *
              </label>
              <UiInput
                id="ai-title"
                v-model="aiTitle"
                placeholder="Tiêu đề sau khi rà soát"
              />
            </div>
            <div class="space-y-1.5">
              <label for="ai-desc" class="block text-sm font-medium text-slate-800">
                Mô tả / Ghi chú
              </label>
              <UiInput id="ai-desc" v-model="aiDescription" placeholder="Ghi chú nguồn tệp" />
            </div>
          </div>

          <div class="flex flex-wrap items-center justify-between gap-2">
            <h3 class="text-sm font-semibold text-slate-900">
              Bảng rà soát & chỉnh sửa ({{ aiRows.length }} bài tập)
            </h3>
            <UiButton variant="outline" size="sm" @click="addAiRow">
              <Plus class="h-4 w-4" aria-hidden="true" />
              <span>Thêm dòng</span>
            </UiButton>
          </div>

          <div class="overflow-x-auto rounded-xl border border-slate-200">
            <table class="w-full min-w-[880px] border-collapse text-left text-sm">
              <thead
                class="bg-slate-50 text-xs font-semibold uppercase tracking-wide text-slate-600"
              >
                <tr>
                  <th class="px-3 py-2.5">Ngày</th>
                  <th class="px-3 py-2.5">Độ tin cậy</th>
                  <th class="px-3 py-2.5">Bài tập thư viện</th>
                  <th class="px-3 py-2.5">Tên hiển thị *</th>
                  <th class="px-3 py-2.5">Hiệp</th>
                  <th class="px-3 py-2.5">Lần lặp *</th>
                  <th class="px-3 py-2.5">Nghỉ (s)</th>
                  <th class="px-3 py-2.5">Ghi chú</th>
                  <th class="px-3 py-2.5 text-center">Xóa</th>
                </tr>
              </thead>
              <tbody class="divide-y divide-slate-100 bg-white">
                <tr v-for="(row, index) in aiRows" :key="row.localKey">
                  <td class="w-16 px-2 py-2">
                    <UiInput v-model.number="row.dayIndex" type="number" class="min-h-9 px-2" />
                  </td>
                  <td class="w-24 px-2 py-2">
                    <UiBadge
                      v-if="row.confidence !== null"
                      :variant="getConfidenceBadgeVariant(row.confidence)"
                    >
                      {{ Math.round(row.confidence * 100) }}%
                    </UiBadge>
                    <UiBadge v-else variant="outline">Thủ công</UiBadge>
                  </td>
                  <td class="w-44 px-2 py-2">
                    <select
                      :value="row.exerciseId"
                      class="flex h-9 w-full rounded-lg border border-slate-300 bg-white px-2 text-xs text-slate-900"
                      @change="
                        onExerciseSelectChange(row, ($event.target as HTMLSelectElement).value)
                      "
                    >
                      <option value="">-- Chưa khớp --</option>
                      <option v-for="ex in exercises" :key="ex.id" :value="ex.id">
                        {{ ex.name }}
                      </option>
                    </select>
                  </td>
                  <td class="min-w-44 px-2 py-2">
                    <UiInput v-model="row.displayName" class="min-h-9 px-2" />
                  </td>
                  <td class="w-16 px-2 py-2">
                    <UiInput v-model.number="row.sets" type="number" class="min-h-9 px-2" />
                  </td>
                  <td class="w-24 px-2 py-2">
                    <UiInput v-model="row.reps" class="min-h-9 px-2" />
                  </td>
                  <td class="w-20 px-2 py-2">
                    <UiInput v-model.number="row.restSeconds" type="number" class="min-h-9 px-2" />
                  </td>
                  <td class="min-w-36 px-2 py-2">
                    <UiInput v-model="row.note" class="min-h-9 px-2" />
                  </td>
                  <td class="w-14 px-2 py-2 text-center">
                    <UiButton
                      variant="ghost"
                      size="icon"
                      class="h-9 w-9 text-red-600 hover:bg-red-50 hover:text-red-700"
                      aria-label="Xóa dòng bóc tách"
                      @click="removeAiRow(index)"
                    >
                      <Trash2 class="h-4 w-4" aria-hidden="true" />
                    </UiButton>
                  </td>
                </tr>
              </tbody>
            </table>
          </div>

          <!-- Mandatory PT Review Checkbox -->
          <label
            class="flex cursor-pointer items-start gap-3 rounded-xl border border-amber-300 bg-amber-50 p-4 text-sm text-amber-950"
          >
            <input
              v-model="aiReviewedConfirmed"
              type="checkbox"
              class="mt-0.5 h-4 w-4 rounded border-amber-500 text-emerald-600 focus:ring-emerald-600"
            />
            <span>
              <strong>Tôi đã rà soát kỹ từng bài tập trước khi lưu</strong> — tôi xác nhận số hiệp,
              số lần lặp, thời gian nghỉ và mức độ an toàn với tình trạng chấn thương của hội viên.
            </span>
          </label>

          <div class="flex flex-wrap justify-end gap-3">
            <UiButton
              variant="outline"
              :disabled="saving || !canSaveAiDraft"
              @click="saveAiPlan(false)"
            >
              Lưu bản nháp
            </UiButton>
            <UiButton :disabled="saving || !canPublishAi" @click="saveAiPlan(true)">
              <Loader2 v-if="saving" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <CheckCircle2 v-else class="h-4 w-4" aria-hidden="true" />
              <span>Xuất bản chính thức</span>
            </UiButton>
          </div>
        </div>
      </div>
    </UiCard>

    <!-- Authored Plans List -->
    <UiCard>
      <template #header>
        <div class="flex flex-wrap items-center justify-between gap-2">
          <h2 class="text-base font-bold text-slate-900">
            Giáo án đã tạo ({{ filteredPlans.length }})
          </h2>
          <p v-if="selectedMember" class="text-xs text-slate-500">
            Đang lọc theo hội viên: <strong>{{ selectedMember.fullName }}</strong>
          </p>
        </div>
      </template>

      <div v-if="loadingInit" class="flex items-center justify-center py-8 text-sm text-slate-500">
        <Loader2 class="mr-2 h-4 w-4 animate-spin" aria-hidden="true" />
        Đang tải danh sách giáo án...
      </div>

      <div
        v-else-if="filteredPlans.length === 0"
        class="rounded-xl border border-dashed border-slate-200 py-10 text-center text-sm text-slate-500"
      >
        Chưa có giáo án nào cho hội viên đang chọn. Hãy soạn thủ công hoặc bóc tách từ tệp
        .docx/.pdf ở trên.
      </div>

      <div v-else class="space-y-3">
        <div
          v-for="plan in filteredPlans"
          :key="plan.id"
          class="flex flex-col gap-3 rounded-xl border border-slate-200 bg-white p-4 sm:flex-row sm:items-center sm:justify-between"
        >
          <div class="min-w-0 space-y-1.5">
            <div class="flex flex-wrap items-center gap-2">
              <p class="truncate text-sm font-bold text-slate-900">{{ plan.title }}</p>
              <UiBadge :variant="plan.status === 'Published' ? 'success' : 'warning'">
                {{ getWorkoutStatusLabel(plan.status) }}
              </UiBadge>
              <UiBadge :variant="plan.source === 'PtAiExtract' ? 'secondary' : 'outline'">
                {{ getWorkoutSourceLabel(plan.source) }}
              </UiBadge>
              <UiBadge v-if="plan.isActive" variant="default">Đang áp dụng</UiBadge>
              <UiBadge v-if="plan.hasActiveInjuryAlert" variant="destructive">
                {{
                  plan.activeInjuryLabels?.length
                    ? `Chấn thương: ${plan.activeInjuryLabels.join(', ')}`
                    : 'Cảnh báo chấn thương'
                }}
              </UiBadge>
            </div>
            <p class="text-xs text-slate-600">
              Hội viên: <strong>{{ plan.memberName }}</strong> · {{ plan.items.length }} bài tập ·
              Cập nhật: {{ formatDateTimeVi(plan.updatedAt) }}
            </p>
            <p v-if="plan.description" class="line-clamp-2 text-xs text-slate-500">
              {{ plan.description }}
            </p>
          </div>
          <div class="flex shrink-0 flex-wrap gap-2">
            <UiButton variant="outline" size="sm" @click="loadPlanIntoManualEditor(plan)">
              Chỉnh sửa
            </UiButton>
            <UiButton
              v-if="plan.status === 'Draft'"
              size="sm"
              :disabled="saving"
              @click="quickPublishPlan(plan)"
            >
              Xuất bản
            </UiButton>
          </div>
        </div>
      </div>
    </UiCard>
  </div>
</template>
