<script setup lang="ts">
import {
  BookOpen,
  Bot,
  CalendarDays,
  ChevronDown,
  ChevronUp,
  Droplets,
  Dumbbell,
  Flame,
  Info,
  Loader2,
  Lock,
  Plus,
  RefreshCw,
  Route,
  Search,
  Send,
  ShieldAlert,
  Sparkles,
  Trash2,
  UserCheck,
  Utensils,
} from 'lucide-vue-next'
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { RouterLink } from 'vue-router'
import { formatDateTimeVi, formatDateVi, formatTimeVi } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  listFoodItemsApi,
  resolveFoodImageUrl,
  type FoodItemDto,
} from '@/services/exerciseApi'
import {
  AI_DISCLOSURE_VI,
  AI_ESCALATION_HINT_VI,
  AI_MEDICAL_DISCLAIMER_VI,
  deleteIntakeApi,
  generateAiRoadmapApi,
  getAiRoadmapQuotaApi,
  getDailySummaryApi,
  getLatestAiRoadmapApi,
  getTodayVietnamDateIso,
  isSnackMealType,
  listAiChatMessagesApi,
  logIntakeApi,
  MEAL_TYPE_OPTIONS,
  sendAiChatMessageApi,
  updateTodayDayTypeApi,
  type AiChatMessageDto,
  type AiRoadmapDto,
  type AiRoadmapQuotaDto,
  type DailyNutritionSummaryDto,
  type MealType,
} from '@/services/nutritionApi'

type NutritionTab = 'daily' | 'ai-roadmap' | 'ai-assistant'

const TAB_ITEMS = [
  { id: 'daily', label: 'Hằng ngày', icon: Utensils },
  { id: 'ai-roadmap', label: 'Lộ trình AI', icon: Route },
  { id: 'ai-assistant', label: 'Trợ lý AI', icon: Bot },
] as const

const numberFormatter = new Intl.NumberFormat('vi-VN', {
  maximumFractionDigits: 1,
})

const integerFormatter = new Intl.NumberFormat('vi-VN', {
  maximumFractionDigits: 0,
})

const todayVietnam = getTodayVietnamDateIso()
const activeTab = ref<NutritionTab>('daily')
const selectedDate = ref<string>(todayVietnam)

const summary = ref<DailyNutritionSummaryDto | null>(null)
const isLoadingSummary = ref(false)
const isUpdatingDayType = ref(false)
const summaryError = ref('')
const feedbackMessage = ref('')
const sourcesExpanded = ref(false)

// Intake logger state
const mealType = ref<MealType>('Breakfast')
const foodSearch = ref('')
const foodOptions = ref<FoodItemDto[]>([])
const isLoadingFoods = ref(false)
const foodLoadError = ref('')
const selectedFoodId = ref('')
const servingsInput = ref('1')
const isLoggingIntake = ref(false)
const intakeError = ref('')
const deletingLogId = ref<string | null>(null)

// AI Roadmap state (Tab 2)
const ROADMAP_DAYS_OPTIONS = [3, 4, 5] as const
const selectedDaysPerWeek = ref<number>(3)
const roadmap = ref<AiRoadmapDto | null>(null)
const roadmapQuota = ref<AiRoadmapQuotaDto | null>(null)
const roadmapLoaded = ref(false)
const isLoadingRoadmap = ref(false)
const isGeneratingRoadmap = ref(false)
const roadmapError = ref('')
const roadmapFeedback = ref('')

// AI Chatbot RAG state (Tab 3 — BR-36, BR-37, BR-38)
const CHAT_PAGE_SIZE = 20
const CHAT_SUGGESTIONS = [
  'Giờ mở cửa phòng tập?',
  'Cách cài đặt ứng dụng PWA?',
  'Quy định hủy lịch PT trước 3 giờ?',
  'Quy trình bảo lưu gói tập?',
] as const

const chatMessages = ref<AiChatMessageDto[]>([])
const chatMatchedDocsByMessageId = ref<Record<number, string[]>>({})
const chatTier = ref<string>('Public')
const chatTierLabel = ref<string>('Kho công khai')
const chatHasMore = ref(false)
const chatNextBeforeId = ref<number | null>(null)
const chatLoaded = ref(false)
const isLoadingChat = ref(false)
const isLoadingOlderChat = ref(false)
const isSendingChat = ref(false)
const chatError = ref('')
const chatQuestion = ref('')
const chatScrollRef = ref<HTMLElement | null>(null)
const chatDisclaimerVi = ref<string>(AI_MEDICAL_DISCLAIMER_VI)
const chatDisclosureVi = ref<string>(AI_DISCLOSURE_VI)
const chatEscalationHintVi = ref<string>(AI_ESCALATION_HINT_VI)

const isPublicChatTier = computed<boolean>(() => chatTier.value !== 'Full')

const roadmapSourceBadgeLabel = computed<string>(() => {
  if (!roadmap.value) return ''
  if (roadmap.value.generatedSource === 'Gemini') {
    return 'Gemini AI'
  }
  return roadmap.value.isUnder18
    ? 'Lộ trình mẫu an toàn (<18 tuổi)'
    : 'Lộ trình mẫu theo TDEE'
})

const hasRoadmapMacros = computed<boolean>(
  () =>
    roadmap.value !== null &&
    !roadmap.value.isUnder18 &&
    roadmap.value.payload.targetKcal !== null,
)

let foodSearchTimer: ReturnType<typeof setTimeout> | null = null

const isViewingToday = computed<boolean>(() => selectedDate.value === todayVietnam)

const target = computed(() => summary.value?.target ?? null)

const isUnder18 = computed<boolean>(() => Boolean(target.value?.isUnder18))

const hasMacroTargets = computed<boolean>(
  () =>
    target.value !== null &&
    !target.value.isUnder18 &&
    target.value.targetKcal !== null,
)

const isSnackMeal = computed<boolean>(() => isSnackMealType(mealType.value))

const selectedFood = computed<FoodItemDto | null>(
  () => foodOptions.value.find((item) => item.id === selectedFoodId.value) ?? null,
)

const parsedServings = computed<number>(() => {
  const numeric = Number(servingsInput.value)
  return Number.isFinite(numeric) ? numeric : Number.NaN
})

const estimatedPreview = computed(() => {
  const food = selectedFood.value
  const s = parsedServings.value
  if (!food || !Number.isFinite(s) || s <= 0 || s > 20) {
    return null
  }
  return {
    kcal: Math.round(food.calories * s * 10) / 10,
    proteinG: Math.round(food.proteinG * s * 10) / 10,
    carbG: Math.round(food.carbG * s * 10) / 10,
    fatG: Math.round(food.fatG * s * 10) / 10,
  }
})

const macroCards = computed(() => {
  if (!summary.value || !target.value || !hasMacroTargets.value) {
    return []
  }
  const { totals, percentages } = summary.value
  const t = target.value
  return [
    {
      key: 'kcal',
      label: 'Năng lượng (Calo)',
      unit: 'kcal',
      actual: totals.totalKcal,
      target: t.targetKcal ?? 0,
      percent: percentages.kcalPercent ?? 0,
      barBase: 'bg-[#c8f135]',
    },
    {
      key: 'protein',
      label: 'Chất đạm (Protein)',
      unit: 'g',
      actual: totals.totalProteinG,
      target: t.proteinG ?? 0,
      percent: percentages.proteinPercent ?? 0,
      barBase: 'bg-[#2bc4ff]',
    },
    {
      key: 'carb',
      label: 'Tinh bột (Carb)',
      unit: 'g',
      actual: totals.totalCarbG,
      target: t.carbG ?? 0,
      percent: percentages.carbPercent ?? 0,
      barBase: 'bg-amber-400',
    },
    {
      key: 'fat',
      label: 'Chất béo (Fat)',
      unit: 'g',
      actual: totals.totalFatG,
      target: t.fatG ?? 0,
      percent: percentages.fatPercent ?? 0,
      barBase: 'bg-violet-400',
    },
  ]
})

function formatDecimal(val: number): string {
  return numberFormatter.format(val)
}

function formatInt(val: number): string {
  return integerFormatter.format(Math.round(val))
}

function formatIsoDateVi(isoDate: string): string {
  const parts = isoDate.split('-')
  if (parts.length !== 3) {
    return formatDateVi(isoDate)
  }
  return `${parts[2]}/${parts[1]}/${parts[0]}`
}

function resolveErrorMessage(err: unknown, fallback: string): string {
  if (err instanceof ApiError) {
    return err.message
  }
  return fallback
}

function getProgressBarWidth(percent: number): string {
  const clamped = Math.max(0, Math.min(100, percent))
  return `${clamped}%`
}

function getProgressBarColor(percent: number, defaultClass: string): string {
  if (percent > 110) return 'bg-rose-500'
  if (percent >= 95) return 'bg-amber-400'
  return defaultClass
}

async function loadSummary(): Promise<void> {
  isLoadingSummary.value = true
  summaryError.value = ''
  try {
    summary.value = await getDailySummaryApi(selectedDate.value)
  } catch (err) {
    summaryError.value = resolveErrorMessage(
      err,
      'Không thể tải dữ liệu dinh dưỡng hằng ngày. Vui lòng thử lại.',
    )
  } finally {
    isLoadingSummary.value = false
  }
}

async function loadFoods(): Promise<void> {
  isLoadingFoods.value = true
  foodLoadError.value = ''
  try {
    const items = await listFoodItemsApi({
      snackOnly: isSnackMealType(mealType.value),
      search: foodSearch.value.trim() || undefined,
    })
    foodOptions.value = items
    if (!items.some((item) => item.id === selectedFoodId.value)) {
      selectedFoodId.value = items[0]?.id ?? ''
    }
  } catch (err) {
    foodOptions.value = []
    selectedFoodId.value = ''
    foodLoadError.value = resolveErrorMessage(
      err,
      'Không thể tải danh mục thực phẩm. Vui lòng thử lại.',
    )
  } finally {
    isLoadingFoods.value = false
  }
}

function scheduleFoodSearch(): void {
  if (foodSearchTimer) {
    clearTimeout(foodSearchTimer)
  }
  foodSearchTimer = setTimeout(() => {
    void loadFoods()
  }, 250)
}

async function handleToggleDayType(isTrainingDay: boolean): Promise<void> {
  if (!isViewingToday.value || isUpdatingDayType.value) {
    return
  }
  if (target.value?.isTrainingDay === isTrainingDay) {
    return
  }

  isUpdatingDayType.value = true
  summaryError.value = ''
  feedbackMessage.value = ''
  try {
    await updateTodayDayTypeApi(isTrainingDay)
    feedbackMessage.value = isTrainingDay
      ? 'Đã chuyển hôm nay sang Ngày tập (+500 ml nước theo ACSM 2007).'
      : 'Đã chuyển hôm nay sang Ngày nghỉ (áp dụng mức nước nền EFSA 2010).'
    await loadSummary()
  } catch (err) {
    summaryError.value = resolveErrorMessage(
      err,
      'Không thể cập nhật loại ngày. Vui lòng thử lại.',
    )
  } finally {
    isUpdatingDayType.value = false
  }
}

function jumpToToday(): void {
  selectedDate.value = todayVietnam
}

async function handleLogIntake(): Promise<void> {
  intakeError.value = ''
  feedbackMessage.value = ''

  if (!selectedFoodId.value) {
    intakeError.value = 'Vui lòng chọn một món ăn từ danh sách.'
    return
  }

  const servings = parsedServings.value
  if (!Number.isFinite(servings) || servings <= 0 || servings > 20) {
    intakeError.value = 'Số khẩu phần phải lớn hơn 0 và không vượt quá 20.'
    return
  }

  isLoggingIntake.value = true
  try {
    const created = await logIntakeApi({
      logDate: selectedDate.value,
      mealType: mealType.value,
      foodItemId: selectedFoodId.value,
      servings,
    })
    feedbackMessage.value = `Đã ghi nhận "${created.foodName}" (${created.mealTypeLabel}) — ${formatDecimal(created.kcal)} kcal.`
    servingsInput.value = '1'
    await loadSummary()
  } catch (err) {
    intakeError.value = resolveErrorMessage(
      err,
      'Không thể ghi nhận bữa ăn. Vui lòng kiểm tra lại dữ liệu.',
    )
  } finally {
    isLoggingIntake.value = false
  }
}

async function handleDeleteLog(logId: string, foodName: string): Promise<void> {
  if (deletingLogId.value) {
    return
  }
  deletingLogId.value = logId
  summaryError.value = ''
  feedbackMessage.value = ''
  try {
    await deleteIntakeApi(logId)
    feedbackMessage.value = `Đã xóa món "${foodName}" khỏi nhật ký ngày ${formatIsoDateVi(selectedDate.value)}.`
    await loadSummary()
  } catch (err) {
    summaryError.value = resolveErrorMessage(
      err,
      'Không thể xóa bản ghi bữa ăn. Vui lòng thử lại.',
    )
  } finally {
    deletingLogId.value = null
  }
}

async function loadRoadmapData(): Promise<void> {
  isLoadingRoadmap.value = true
  roadmapError.value = ''
  try {
    const [latest, quota] = await Promise.all([
      getLatestAiRoadmapApi(),
      getAiRoadmapQuotaApi(),
    ])
    roadmap.value = latest
    roadmapQuota.value = quota
    if (latest && (latest.daysPerWeek === 3 || latest.daysPerWeek === 4 || latest.daysPerWeek === 5)) {
      selectedDaysPerWeek.value = latest.daysPerWeek
    }
    roadmapLoaded.value = true
  } catch (err) {
    roadmapError.value = resolveErrorMessage(
      err,
      'Không thể tải thông tin lộ trình AI. Vui lòng thử lại.',
    )
  } finally {
    isLoadingRoadmap.value = false
  }
}

async function handleGenerateRoadmap(): Promise<void> {
  if (isGeneratingRoadmap.value) {
    return
  }
  isGeneratingRoadmap.value = true
  roadmapError.value = ''
  roadmapFeedback.value = ''
  try {
    const created = await generateAiRoadmapApi(selectedDaysPerWeek.value)
    roadmap.value = created
    roadmapFeedback.value =
      created.generatedSource === 'Gemini'
        ? 'Đã tạo lộ trình AI mới thành công từ Gemini AI (đã hậu kiểm 100% bài tập an toàn).'
        : 'Đã tạo lộ trình mẫu an toàn thành công (chế độ dự phòng khi Gemini chưa sẵn sàng hoặc đang bận).'
    roadmapQuota.value = await getAiRoadmapQuotaApi()
  } catch (err) {
    roadmapError.value = resolveErrorMessage(
      err,
      'Không thể tạo lộ trình AI lúc này. Vui lòng thử lại sau.',
    )
  } finally {
    isGeneratingRoadmap.value = false
  }
}

async function loadChatHistory(): Promise<void> {
  isLoadingChat.value = true
  chatError.value = ''
  try {
    const history = await listAiChatMessagesApi({ limit: CHAT_PAGE_SIZE })
    chatMessages.value = history.items
    chatHasMore.value = history.hasMore
    chatNextBeforeId.value = history.nextBeforeId
    chatTier.value = history.tier
    chatTierLabel.value = history.tierLabel
    chatLoaded.value = true
    await nextTick()
    scrollChatToBottom()
  } catch (err) {
    chatError.value = resolveErrorMessage(
      err,
      'Không thể tải lịch sử trò chuyện AI. Vui lòng thử lại.',
    )
  } finally {
    isLoadingChat.value = false
  }
}

async function loadOlderChatMessages(): Promise<void> {
  if (!chatHasMore.value || !chatNextBeforeId.value || isLoadingOlderChat.value) {
    return
  }
  const el = chatScrollRef.value
  const prevHeight = el?.scrollHeight ?? 0

  isLoadingOlderChat.value = true
  chatError.value = ''
  try {
    const history = await listAiChatMessagesApi({
      beforeId: chatNextBeforeId.value,
      limit: CHAT_PAGE_SIZE,
    })
    const existingIds = new Set(chatMessages.value.map((m) => m.id))
    const olderItems = history.items.filter((m) => !existingIds.has(m.id))
    chatMessages.value = [...olderItems, ...chatMessages.value]
    chatHasMore.value = history.hasMore
    chatNextBeforeId.value = history.nextBeforeId
    chatTier.value = history.tier
    chatTierLabel.value = history.tierLabel
    await nextTick()
    if (el) {
      el.scrollTop += el.scrollHeight - prevHeight
    }
  } catch (err) {
    chatError.value = resolveErrorMessage(
      err,
      'Không thể tải thêm tin nhắn cũ. Vui lòng thử lại.',
    )
  } finally {
    isLoadingOlderChat.value = false
  }
}

async function handleSendChat(presetQuestion?: string): Promise<void> {
  const question = (presetQuestion ?? chatQuestion.value).trim()
  if (!question || isSendingChat.value) {
    return
  }

  chatError.value = ''
  isSendingChat.value = true
  if (!presetQuestion) {
    chatQuestion.value = ''
  }

  try {
    const reply = await sendAiChatMessageApi(question)
    chatTier.value = reply.tier
    chatTierLabel.value = reply.tierLabel
    chatDisclaimerVi.value = reply.disclaimerVi
    chatDisclosureVi.value = reply.aiDisclosureVi
    chatEscalationHintVi.value = reply.escalationHintVi

    chatMessages.value = [...chatMessages.value, reply.userMessage, reply.assistantMessage]
    if (reply.matchedDocTitles.length > 0) {
      chatMatchedDocsByMessageId.value = {
        ...chatMatchedDocsByMessageId.value,
        [reply.assistantMessage.id]: reply.matchedDocTitles,
      }
    }
    await nextTick()
    scrollChatToBottom()
  } catch (err) {
    if (!presetQuestion) {
      chatQuestion.value = question
    }
    chatError.value = resolveErrorMessage(
      err,
      'Không thể gửi câu hỏi tới trợ lý AI lúc này. Vui lòng thử lại.',
    )
  } finally {
    isSendingChat.value = false
  }
}

function scrollChatToBottom(): void {
  const el = chatScrollRef.value
  if (el) {
    el.scrollTop = el.scrollHeight
  }
}

function getMatchedDocTitles(messageId: number): string[] {
  return chatMatchedDocsByMessageId.value[messageId] ?? []
}

watch(activeTab, (tab) => {
  if (tab === 'ai-roadmap' && !roadmapLoaded.value && !isLoadingRoadmap.value) {
    void loadRoadmapData()
  }
  if (tab === 'ai-assistant' && !chatLoaded.value && !isLoadingChat.value) {
    void loadChatHistory()
  }
})

watch(selectedDate, (nextDate) => {
  if (!nextDate) {
    return
  }
  feedbackMessage.value = ''
  intakeError.value = ''
  void loadSummary()
})

watch(mealType, () => {
  intakeError.value = ''
  selectedFoodId.value = ''
  void loadFoods()
})

watch(foodSearch, () => {
  scheduleFoodSearch()
})

onMounted(() => {
  void loadSummary()
  void loadFoods()
})

onBeforeUnmount(() => {
  if (foodSearchTimer) {
    clearTimeout(foodSearchTimer)
  }
})
</script>

<template>
  <div class="space-y-4 pt-3">
    <!-- Tabs -->
    <div
      class="flex items-center gap-1 rounded-full border border-white/10 bg-[#14181e] p-1"
      role="tablist"
      aria-label="Chức năng AI và Dinh dưỡng"
    >
      <button
        v-for="tab in TAB_ITEMS"
        :key="tab.id"
        type="button"
        role="tab"
        :aria-selected="activeTab === tab.id"
        :class="[
          'flex min-h-11 flex-1 cursor-pointer items-center justify-center gap-1.5 rounded-full px-2.5 text-xs font-extrabold whitespace-nowrap transition',
          activeTab === tab.id
            ? 'bg-[#c8f135] text-[#0b0e11] shadow-[0_0_16px_rgba(200,241,53,0.28)]'
            : 'text-white/65 hover:text-white',
        ]"
        @click="activeTab = tab.id"
      >
        <component :is="tab.icon" class="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
        <span>{{ tab.label }}</span>
      </button>
    </div>

    <!-- TAB 1: DINH DƯỠNG HẰNG NGÀY -->
    <div v-if="activeTab === 'daily'" class="space-y-4">
      <!-- Date bar -->
      <section class="rounded-[1.75rem] border border-white/8 bg-[#14181e] p-4">
        <div class="space-y-2.5">
          <label
            for="nutrition-date"
            class="flex items-center gap-1.5 text-xs font-bold text-white/75"
          >
            <CalendarDays class="h-4 w-4 text-[#c8f135]" aria-hidden="true" />
            <span>Ngày theo dõi (giờ Việt Nam)</span>
          </label>
          <div class="flex items-center gap-2">
            <input
              id="nutrition-date"
              v-model="selectedDate"
              type="date"
              :max="todayVietnam"
              class="min-h-12 min-w-0 flex-1 rounded-2xl border border-white/12 bg-[#0f1318] px-3.5 text-base font-semibold text-white [color-scheme:dark] focus:border-[#c8f135] focus:outline-none"
            />
            <button
              type="button"
              class="min-h-12 shrink-0 cursor-pointer rounded-full border border-white/14 bg-white/[0.06] px-4 text-xs font-extrabold text-white transition hover:border-[#c8f135]/45 disabled:opacity-45"
              :disabled="isViewingToday || isLoadingSummary"
              @click="jumpToToday"
            >
              Hôm nay
            </button>
            <button
              type="button"
              class="flex h-12 w-12 shrink-0 cursor-pointer items-center justify-center rounded-full border border-white/14 bg-white/[0.06] text-white/80 transition hover:text-white disabled:opacity-45"
              aria-label="Tải lại dữ liệu dinh dưỡng"
              :disabled="isLoadingSummary"
              @click="loadSummary"
            >
              <RefreshCw
                :class="['h-4 w-4', isLoadingSummary ? 'animate-spin' : '']"
                aria-hidden="true"
              />
            </button>
          </div>
        </div>
      </section>

      <div
        v-if="summaryError"
        role="alert"
        class="rounded-2xl border border-rose-400/35 bg-rose-500/14 px-4 py-3 text-xs font-semibold text-rose-200"
      >
        {{ summaryError }}
      </div>

      <div
        v-if="feedbackMessage"
        role="status"
        class="rounded-2xl border border-[#c8f135]/35 bg-[#c8f135]/12 px-4 py-3 text-xs font-semibold text-[#d7fa5a]"
      >
        {{ feedbackMessage }}
      </div>

      <!-- Loading state -->
      <div
        v-if="isLoadingSummary && !summary"
        class="flex items-center justify-center gap-2 rounded-[1.75rem] border border-white/8 bg-[#14181e] py-10 text-xs text-white/55"
      >
        <Loader2 class="h-5 w-5 animate-spin text-[#c8f135]" aria-hidden="true" />
        <span>Đang tải định mức và nhật ký dinh dưỡng...</span>
      </div>

      <template v-else-if="summary">
        <!-- Profile incomplete alert -->
        <div
          v-if="!summary.isProfileComplete"
          role="note"
          class="space-y-3 rounded-[1.6rem] border border-amber-400/35 bg-amber-400/12 p-4 text-xs text-amber-100"
        >
          <p class="font-bold text-amber-200">Chưa đủ thông tin thể trạng</p>
          <p class="leading-relaxed">
            {{
              summary.promptMessageVi ??
              'Vui lòng cập nhật chiều cao và cân nặng trong hồ sơ cá nhân để hệ thống tự động tính mục tiêu dinh dưỡng hằng ngày.'
            }}
          </p>
          <RouterLink
            to="/member/account"
            class="inline-flex min-h-11 items-center justify-center rounded-full bg-[#c8f135] px-5 text-xs font-extrabold text-[#0b0e11]"
          >
            Cập nhật hồ sơ thể trạng
          </RouterLink>
        </div>

        <!-- Target card: Day-type toggle + Snapshot metadata -->
        <section
          v-if="target"
          class="space-y-4 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-4"
        >
          <div class="space-y-2 border-b border-white/8 pb-3">
            <div class="flex flex-wrap items-center justify-between gap-2">
              <h2 class="text-base font-extrabold text-white">
                Mục tiêu ngày {{ formatIsoDateVi(target.targetDate) }}
              </h2>
              <span
                class="rounded-full border px-2.5 py-0.5 text-[10px] font-bold"
                :class="
                  target.isTrainingDay
                    ? 'border-[#c8f135]/40 bg-[#c8f135]/14 text-[#c8f135]'
                    : 'border-white/14 bg-white/[0.06] text-white/75'
                "
              >
                {{ target.isTrainingDay ? 'Ngày tập' : 'Ngày nghỉ' }}
              </span>
            </div>
            <p class="text-[11px] text-white/50">
              {{ target.goalSnapshotLabel }} · PAL {{ target.pal }} · {{ target.formulaVersion }}
            </p>
            <div class="flex flex-wrap gap-1.5">
              <span
                v-if="!summary.isToday"
                class="inline-flex items-center gap-1 rounded-full border border-white/14 bg-white/[0.06] px-2.5 py-0.5 text-[10px] font-bold text-white/70"
              >
                <Lock class="h-3 w-3" aria-hidden="true" />
                <span>Bất biến (BR-23)</span>
              </span>
              <span
                v-if="target.bmiAdjustedClampApplied"
                class="rounded-full border border-amber-400/35 bg-amber-400/14 px-2.5 py-0.5 text-[10px] font-bold text-amber-200"
              >
                Hiệu chỉnh BMI ≥ 30
              </span>
            </div>
          </div>

          <!-- Day Type Toggle -->
          <div class="space-y-2">
            <div class="flex items-center justify-between gap-2">
              <span class="text-xs font-bold text-white/75">Loại ngày luyện tập</span>
              <span v-if="!summary.isToday" class="text-[11px] text-white/45">
                Chỉ chỉnh được hôm nay
              </span>
            </div>
            <div class="grid grid-cols-2 gap-2">
              <button
                type="button"
                :disabled="!summary.isToday || isUpdatingDayType"
                class="flex min-h-12 cursor-pointer items-center justify-center gap-1.5 rounded-full border px-2 text-xs font-extrabold whitespace-nowrap transition disabled:cursor-not-allowed disabled:opacity-55"
                :class="
                  target.isTrainingDay
                    ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                    : 'border-white/14 bg-white/[0.05] text-white/75 hover:text-white'
                "
                @click="handleToggleDayType(true)"
              >
                <Flame class="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
                <span>Ngày tập (+500ml)</span>
              </button>
              <button
                type="button"
                :disabled="!summary.isToday || isUpdatingDayType"
                class="flex min-h-12 cursor-pointer items-center justify-center gap-1.5 rounded-full border px-3 text-xs font-extrabold transition disabled:cursor-not-allowed disabled:opacity-55"
                :class="
                  !target.isTrainingDay
                    ? 'border-white bg-white text-[#0b0e11]'
                    : 'border-white/14 bg-white/[0.05] text-white/75 hover:text-white'
                "
                @click="handleToggleDayType(false)"
              >
                <Droplets class="h-4 w-4 shrink-0" aria-hidden="true" />
                <span>Ngày nghỉ</span>
              </button>
            </div>
            <p v-if="!summary.isToday" class="text-[11px] text-white/45">
              Bản chụp mục tiêu của các ngày trước là bất biến theo quy định BR-23.
            </p>
          </div>

          <!-- BR-06 Under-18 safeguard -->
          <div
            v-if="isUnder18"
            role="note"
            class="flex items-start gap-2.5 rounded-2xl border border-amber-400/35 bg-amber-400/12 p-3.5 text-xs leading-relaxed text-amber-100"
          >
            <ShieldAlert class="mt-0.5 h-4 w-4 shrink-0 text-amber-300" aria-hidden="true" />
            <div>
              <p class="font-bold text-amber-200">Bảo vệ hội viên dưới 18 tuổi (BR-06)</p>
              <p class="mt-0.5">{{ target.guidanceVi }}</p>
            </div>
          </div>

          <!-- Adult missing DOB/Gender warning -->
          <div
            v-else-if="!hasMacroTargets"
            role="note"
            class="space-y-2.5 rounded-2xl border border-[#2bc4ff]/30 bg-[#2bc4ff]/10 p-3.5 text-xs text-[#d4f1ff]"
          >
            <p class="font-bold text-white">Cần bổ sung ngày sinh hoặc giới tính</p>
            <p>{{ target.guidanceVi }}</p>
            <RouterLink
              to="/member/account"
              class="inline-flex min-h-10 items-center justify-center rounded-full border border-[#2bc4ff]/40 bg-black/25 px-4 text-xs font-extrabold text-[#7bd9ff]"
            >
              Mở hồ sơ cá nhân
            </RouterLink>
          </div>

          <!-- Macro Progress Bars (Adult with valid target only) -->
          <div v-if="hasMacroTargets" class="space-y-2.5">
            <div
              v-for="item in macroCards"
              :key="item.key"
              class="space-y-2 rounded-2xl border border-white/8 bg-[#0f1318] p-3.5"
            >
              <div class="flex items-center justify-between gap-2 text-xs">
                <span class="font-bold text-white">{{ item.label }}</span>
                <span class="font-semibold text-white/75 tabular-nums">
                  {{ formatDecimal(item.actual) }} / {{ formatInt(item.target) }} {{ item.unit }}
                  <span class="ml-1 text-white/45">({{ formatDecimal(item.percent) }}%)</span>
                </span>
              </div>
              <div
                class="h-2 w-full overflow-hidden rounded-full bg-white/[0.1]"
                role="progressbar"
                :aria-label="item.label"
                :aria-valuenow="Math.round(item.percent)"
                aria-valuemin="0"
                aria-valuemax="100"
              >
                <div
                  :class="[
                    'h-full rounded-full transition-all duration-300',
                    getProgressBarColor(item.percent, item.barBase),
                  ]"
                  :style="{ width: getProgressBarWidth(item.percent) }"
                />
              </div>
            </div>
          </div>

          <!-- Water target (shown for ALL users including under-18) -->
          <div class="rounded-2xl border border-[#2bc4ff]/30 bg-[#2bc4ff]/10 p-3.5">
            <div class="flex items-center justify-between gap-2">
              <div class="flex items-center gap-2 text-xs font-bold text-[#9de3ff]">
                <Droplets class="h-4 w-4 text-[#2bc4ff]" aria-hidden="true" />
                <span>Nước uống khuyến nghị</span>
              </div>
              <span class="text-base font-black text-white tabular-nums">
                {{ formatInt(target.waterMl) }} ml
              </span>
            </div>
            <p class="mt-1 text-[11px] leading-relaxed text-[#cceeff]/85">
              {{
                target.isTrainingDay
                  ? 'Bao gồm nước nền (EFSA 2010) và +500 ml bù nước ngày tập (ACSM 2007).'
                  : 'Áp dụng mức nước nền hằng ngày theo EFSA (2010).'
              }}
            </p>
          </div>

          <div
            v-if="hasMacroTargets"
            class="flex items-start gap-2 rounded-2xl border border-white/8 bg-white/[0.03] p-3 text-[11px] leading-relaxed text-white/65"
          >
            <Info class="mt-0.5 h-4 w-4 shrink-0 text-[#c8f135]" aria-hidden="true" />
            <p>{{ target.guidanceVi }}</p>
          </div>

          <div class="rounded-2xl border border-[#c8f135]/28 bg-[#c8f135]/[0.08] p-3 text-[11px] leading-relaxed text-[#e3ff73]">
            <span class="font-bold">Khung vận động WHO (2020):</span>
            {{ target.weeklyActivityNoteVi }}
          </div>

          <!-- Expandable 9 Scientific Sources (TBD-06) -->
          <div class="border-t border-white/8 pt-3">
            <button
              type="button"
              class="flex min-h-10 w-full cursor-pointer items-center justify-between gap-2 text-left text-xs font-extrabold text-white/85 transition hover:text-[#c8f135]"
              :aria-expanded="sourcesExpanded"
              @click="sourcesExpanded = !sourcesExpanded"
            >
              <span class="flex items-center gap-2">
                <BookOpen class="h-4 w-4 text-[#c8f135]" aria-hidden="true" />
                <span>9 nguồn chuẩn khoa học (TBD-06)</span>
              </span>
              <ChevronUp v-if="sourcesExpanded" class="h-4 w-4 shrink-0" aria-hidden="true" />
              <ChevronDown v-else class="h-4 w-4 shrink-0" aria-hidden="true" />
            </button>

            <ol v-if="sourcesExpanded" class="mt-2.5 space-y-2">
              <li
                v-for="source in target.sources"
                :key="source.code"
                class="rounded-2xl border border-white/8 bg-[#0f1318] px-3 py-2.5 text-xs"
              >
                <p class="font-bold text-white">
                  {{ source.order }}. {{ source.title }}
                </p>
                <p class="mt-0.5 leading-relaxed text-white/60">{{ source.reference }}</p>
                <p class="mt-1 font-mono text-[10px] text-white/40">{{ source.code }}</p>
              </li>
            </ol>
          </div>
        </section>

        <!-- Intake Logger Form -->
        <section class="space-y-4 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-4">
          <div class="flex flex-wrap items-center justify-between gap-2">
            <h2 class="flex items-center gap-2 text-base font-extrabold text-white">
              <Plus class="h-4 w-4 text-[#c8f135]" aria-hidden="true" />
              <span>Ghi nhận bữa ăn</span>
            </h2>
            <span
              v-if="isSnackMeal"
              class="rounded-full border border-amber-400/35 bg-amber-400/14 px-2.5 py-0.5 text-[10px] font-bold text-amber-200"
            >
              Chỉ món phụ sẵn có (BR-23)
            </span>
          </div>

          <form class="space-y-3.5" @submit.prevent="handleLogIntake">
            <div class="space-y-1.5">
              <span class="block text-xs font-bold text-white/75">Loại bữa ăn</span>
              <div class="grid grid-cols-2 gap-2 sm:grid-cols-4">
                <button
                  v-for="opt in MEAL_TYPE_OPTIONS"
                  :key="opt.value"
                  type="button"
                  class="min-h-11 cursor-pointer rounded-full border px-3 text-xs font-extrabold transition"
                  :class="
                    mealType === opt.value
                      ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                      : 'border-white/12 bg-white/[0.04] text-white/75 hover:text-white'
                  "
                  @click="mealType = opt.value"
                >
                  {{ opt.label }}
                </button>
              </div>
            </div>

            <div class="space-y-1.5">
              <label
                for="food-search"
                class="flex items-center gap-1.5 text-xs font-bold text-white/75"
              >
                <Search class="h-3.5 w-3.5 text-white/50" aria-hidden="true" />
                <span>Tìm món ăn</span>
              </label>
              <input
                id="food-search"
                v-model="foodSearch"
                type="search"
                :placeholder="
                  isSnackMeal
                    ? 'Tìm món phụ (VD: sữa chua, chuối...)'
                    : 'Tìm theo tên món (VD: phở, cơm gà...)'
                "
                class="flex min-h-12 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-4 text-base text-white placeholder:text-white/35 focus:border-[#c8f135] focus:outline-none"
              />
            </div>

            <div
              v-if="foodLoadError"
              role="alert"
              class="rounded-2xl border border-rose-400/35 bg-rose-500/14 px-3.5 py-2.5 text-xs text-rose-200"
            >
              {{ foodLoadError }}
            </div>

            <div class="space-y-1.5">
              <label for="food-select" class="block text-xs font-bold text-white/75">
                Chọn thực phẩm
              </label>
              <div
                v-if="isLoadingFoods"
                class="flex min-h-12 items-center gap-2 rounded-2xl border border-white/10 bg-[#0f1318] px-3.5 text-xs text-white/55"
              >
                <Loader2 class="h-4 w-4 animate-spin text-[#c8f135]" aria-hidden="true" />
                <span>Đang tải danh sách thực phẩm...</span>
              </div>
              <select
                v-else
                id="food-select"
                v-model="selectedFoodId"
                class="flex min-h-12 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-4 text-base font-semibold text-white focus:border-[#c8f135] focus:outline-none disabled:opacity-50"
                :disabled="foodOptions.length === 0"
              >
                <option v-if="foodOptions.length === 0" value="">
                  {{
                    isSnackMeal
                      ? 'Không có món phụ phù hợp trong danh mục'
                      : 'Không tìm thấy thực phẩm phù hợp'
                  }}
                </option>
                <option
                  v-for="food in foodOptions"
                  :key="food.id"
                  :value="food.id"
                >
                  {{ food.name }} — {{ formatDecimal(food.calories) }} kcal / {{ food.servingUnit }}
                </option>
              </select>
            </div>

            <div class="space-y-1.5">
              <label for="food-servings" class="block text-xs font-bold text-white/75">
                Số khẩu phần (tối đa 20)
              </label>
              <input
                id="food-servings"
                v-model="servingsInput"
                type="number"
                inputmode="decimal"
                min="0.1"
                max="20"
                step="0.5"
                placeholder="1"
                class="flex min-h-12 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-4 text-base font-bold text-white tabular-nums focus:border-[#c8f135] focus:outline-none"
              />
            </div>

            <div
              v-if="estimatedPreview && selectedFood"
              class="flex items-center gap-3 rounded-2xl border border-white/10 bg-[#0f1318] p-3 text-xs"
            >
              <img
                v-if="resolveFoodImageUrl(selectedFood.code, selectedFood.imageUrl)"
                :src="resolveFoodImageUrl(selectedFood.code, selectedFood.imageUrl)!"
                :alt="selectedFood.name"
                loading="lazy"
                decoding="async"
                class="h-12 w-12 shrink-0 rounded-xl border border-white/10 object-cover"
              />
              <div class="min-w-0">
                <p class="font-bold text-[#c8f135] tabular-nums">
                  {{ servingsInput }} × {{ selectedFood.servingUnit }} ≈
                  {{ formatDecimal(estimatedPreview.kcal) }} kcal
                </p>
                <p class="mt-0.5 text-white/60 tabular-nums">
                  Đạm {{ formatDecimal(estimatedPreview.proteinG) }}g · Carb
                  {{ formatDecimal(estimatedPreview.carbG) }}g · Béo
                  {{ formatDecimal(estimatedPreview.fatG) }}g
                </p>
              </div>
            </div>

            <div
              v-if="intakeError"
              role="alert"
              class="rounded-2xl border border-rose-400/35 bg-rose-500/14 px-3.5 py-2.5 text-xs text-rose-200"
            >
              {{ intakeError }}
            </div>

            <button
              type="submit"
              class="flex min-h-13 w-full cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e] disabled:cursor-not-allowed disabled:opacity-50"
              :disabled="isLoggingIntake || isLoadingFoods || !selectedFoodId"
            >
              <Loader2 v-if="isLoggingIntake" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <Plus v-else class="h-4 w-4" aria-hidden="true" />
              <span>{{ isLoggingIntake ? 'Đang lưu...' : 'Thêm vào nhật ký' }}</span>
            </button>
          </form>
        </section>

        <!-- Daily Intake Log List -->
        <section class="space-y-3 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-4">
          <div class="flex flex-wrap items-center justify-between gap-2">
            <h2 class="text-base font-extrabold text-white">
              Nhật ký bữa ăn ({{ summary.intakeLogs.length }} món)
            </h2>
            <span class="text-xs font-extrabold text-[#c8f135] tabular-nums">
              {{ formatDecimal(summary.totals.totalKcal) }} kcal
            </span>
          </div>
          <p class="text-[11px] text-white/55 tabular-nums">
            Đạm {{ formatDecimal(summary.totals.totalProteinG) }}g · Tinh bột
            {{ formatDecimal(summary.totals.totalCarbG) }}g · Béo
            {{ formatDecimal(summary.totals.totalFatG) }}g
          </p>

          <div
            v-if="summary.intakeLogs.length === 0"
            class="rounded-2xl border border-dashed border-white/12 py-8 text-center text-xs text-white/55"
          >
            Chưa có bữa ăn nào cho ngày {{ formatIsoDateVi(summary.date) }}.
          </div>

          <ul v-else class="space-y-2">
            <li
              v-for="log in summary.intakeLogs"
              :key="log.id"
              class="flex items-start justify-between gap-2.5 rounded-2xl border border-white/8 bg-white/[0.03] p-3"
            >
              <div class="flex min-w-0 flex-1 items-start gap-2.5">
                <img
                  v-if="resolveFoodImageUrl(log.foodCode, log.foodImageUrl)"
                  :src="resolveFoodImageUrl(log.foodCode, log.foodImageUrl)!"
                  :alt="log.foodName"
                  loading="lazy"
                  decoding="async"
                  class="h-12 w-12 shrink-0 rounded-xl border border-white/10 object-cover"
                />
                <div class="min-w-0 flex-1 space-y-1">
                  <div class="flex flex-wrap items-center gap-1.5">
                    <span
                      class="rounded-full border px-2 py-0.5 text-[10px] font-bold"
                      :class="
                        isSnackMealType(log.mealType)
                          ? 'border-amber-400/35 bg-amber-400/14 text-amber-200'
                          : 'border-white/12 bg-white/[0.06] text-white/75'
                      "
                    >
                      {{ log.mealTypeLabel }}
                    </span>
                    <span class="truncate text-sm font-bold text-white">
                      {{ log.foodName }}
                    </span>
                  </div>
                  <p class="text-[11px] text-white/60 tabular-nums">
                    {{ formatDecimal(log.servings) }} × {{ log.servingUnit }} ·
                    <strong class="text-[#c8f135]">{{ formatDecimal(log.kcal) }} kcal</strong>
                  </p>
                  <p class="text-[10px] text-white/45 tabular-nums">
                    P {{ formatDecimal(log.proteinG) }}g · C {{ formatDecimal(log.carbG) }}g · F
                    {{ formatDecimal(log.fatG) }}g · {{ formatTimeVi(log.loggedAt) }}
                  </p>
                </div>
              </div>
              <button
                type="button"
                class="flex h-10 w-10 shrink-0 cursor-pointer items-center justify-center rounded-full border border-rose-400/25 bg-rose-500/10 text-rose-300 transition hover:bg-rose-500/20 disabled:opacity-45"
                :aria-label="`Xóa món ${log.foodName}`"
                :disabled="deletingLogId === log.id"
                @click="handleDeleteLog(log.id, log.foodName)"
              >
                <Loader2
                  v-if="deletingLogId === log.id"
                  class="h-4 w-4 animate-spin"
                  aria-hidden="true"
                />
                <Trash2 v-else class="h-4 w-4" aria-hidden="true" />
              </button>
            </li>
          </ul>
        </section>
      </template>
    </div>

    <!-- TAB 2: LỘ TRÌNH AI -->
    <div v-else-if="activeTab === 'ai-roadmap'" class="space-y-4">
      <!-- Permanent fixed compliance banner (BR-37) -->
      <div
        class="space-y-2.5 rounded-[1.6rem] border border-amber-400/35 bg-amber-400/12 p-4 text-xs text-amber-100"
        role="note"
        aria-label="Thông báo tuân thủ AI và miễn trừ trách nhiệm y khoa"
      >
        <div class="flex flex-wrap items-center gap-2">
          <span class="inline-flex items-center gap-1 rounded-full border border-amber-400/40 bg-amber-400/18 px-2.5 py-0.5 text-[10px] font-bold text-amber-200">
            <Sparkles class="h-3 w-3" aria-hidden="true" />
            <span>Nội dung tạo bởi AI</span>
          </span>
          <span class="text-[10px] font-bold tracking-wide text-amber-200 uppercase">
            Miễn trừ y khoa
          </span>
        </div>
        <p class="leading-relaxed text-amber-100/90">
          {{ roadmap?.aiDisclosureVi ?? AI_DISCLOSURE_VI }}
          {{ roadmap?.disclaimerVi ?? AI_MEDICAL_DISCLAIMER_VI }}
        </p>
        <p class="leading-relaxed text-amber-100/90">
          {{ roadmap?.escalationHintVi ?? AI_ESCALATION_HINT_VI }}
          <strong>Lộ trình AI chỉ tham khảo và không ghi đè giáo án PT (BR-05).</strong>
        </p>
        <RouterLink
          to="/member/chat"
          class="inline-flex min-h-10 items-center gap-1.5 rounded-full border border-amber-300/40 bg-black/25 px-4 text-xs font-extrabold text-amber-200 hover:bg-black/40"
        >
          <UserCheck class="h-3.5 w-3.5" aria-hidden="true" />
          <span>Chuyển sang PT / Hỗ trợ con người</span>
        </RouterLink>
      </div>

      <!-- Generator Controls -->
      <section class="space-y-4 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-4">
        <div class="flex flex-wrap items-start justify-between gap-2">
          <div>
            <h2 class="text-base font-extrabold text-white">Tạo lộ trình AI</h2>
            <p class="mt-0.5 text-[11px] text-white/55">
              Tự loại trừ chấn thương &amp; máy bảo trì · 0% PII.
            </p>
          </div>
          <span
            v-if="roadmapQuota"
            class="rounded-full border px-2.5 py-0.5 text-[10px] font-bold tabular-nums"
            :class="
              roadmapQuota.remainingToday > 0
                ? 'border-[#c8f135]/35 bg-[#c8f135]/14 text-[#c8f135]'
                : 'border-rose-400/35 bg-rose-500/16 text-rose-200'
            "
          >
            Còn {{ roadmapQuota.remainingToday }}/{{ roadmapQuota.dailyLimit }} lượt
          </span>
        </div>

        <div class="space-y-2">
          <span class="block text-xs font-bold text-white/75">Số buổi tập mỗi tuần</span>
          <div class="grid grid-cols-3 gap-2">
            <button
              v-for="days in ROADMAP_DAYS_OPTIONS"
              :key="days"
              type="button"
              :disabled="isGeneratingRoadmap"
              class="min-h-12 cursor-pointer rounded-full border px-3 text-xs font-extrabold transition disabled:opacity-50"
              :class="
                selectedDaysPerWeek === days
                  ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                  : 'border-white/12 bg-white/[0.04] text-white/75 hover:text-white'
              "
              @click="selectedDaysPerWeek = days"
            >
              {{ days }} ngày/tuần
            </button>
          </div>
        </div>

        <div class="flex gap-2">
          <button
            type="button"
            class="flex min-h-12 flex-1 cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] px-4 text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e] disabled:cursor-not-allowed disabled:opacity-50"
            :disabled="
              isGeneratingRoadmap ||
              isLoadingRoadmap ||
              (roadmapQuota !== null && roadmapQuota.remainingToday <= 0)
            "
            @click="handleGenerateRoadmap"
          >
            <Loader2 v-if="isGeneratingRoadmap" class="h-4 w-4 animate-spin" aria-hidden="true" />
            <Sparkles v-else class="h-4 w-4" aria-hidden="true" />
            <span>{{ isGeneratingRoadmap ? 'Đang tạo...' : 'Tạo lộ trình AI' }}</span>
          </button>
          <button
            type="button"
            class="flex h-12 w-12 shrink-0 cursor-pointer items-center justify-center rounded-full border border-white/14 bg-white/[0.05] text-white/80 hover:text-white disabled:opacity-50"
            aria-label="Tải lại lộ trình AI"
            :disabled="isLoadingRoadmap || isGeneratingRoadmap"
            @click="loadRoadmapData"
          >
            <RefreshCw :class="['h-4 w-4', isLoadingRoadmap ? 'animate-spin' : '']" aria-hidden="true" />
          </button>
        </div>

        <div
          v-if="roadmapQuota && roadmapQuota.remainingToday <= 0"
          class="rounded-2xl border border-amber-400/35 bg-amber-400/12 px-3.5 py-2.5 text-xs text-amber-100"
        >
          Bạn đã dùng hết {{ roadmapQuota.dailyLimit }} lượt hôm nay (TBD-04). Bạn vẫn xem lại được lộ trình đã lưu bên dưới.
        </div>
      </section>

      <div
        v-if="roadmapError"
        role="alert"
        class="rounded-2xl border border-rose-400/35 bg-rose-500/14 px-4 py-3 text-xs text-rose-200"
      >
        {{ roadmapError }}
      </div>

      <div
        v-if="roadmapFeedback"
        role="status"
        class="rounded-2xl border border-[#c8f135]/35 bg-[#c8f135]/12 px-4 py-3 text-xs text-[#d7fa5a]"
      >
        {{ roadmapFeedback }}
      </div>

      <div
        v-if="isLoadingRoadmap && !roadmap"
        class="flex items-center justify-center gap-2 rounded-[1.75rem] border border-white/8 bg-[#14181e] py-10 text-xs text-white/55"
      >
        <Loader2 class="h-5 w-5 animate-spin text-[#c8f135]" aria-hidden="true" />
        <span>Đang tải lộ trình AI gần nhất...</span>
      </div>

      <section
        v-else-if="!roadmap"
        class="space-y-2 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-6 text-center"
      >
        <Route class="mx-auto h-8 w-8 text-white/35" aria-hidden="true" />
        <p class="text-sm font-extrabold text-white">Chưa có lộ trình AI nào</p>
        <p class="text-xs leading-relaxed text-white/55">
          Chọn 3–5 ngày/tuần rồi nhấn <strong>Tạo lộ trình AI</strong> để nhận gợi ý tham khảo an toàn.
        </p>
      </section>

      <template v-else>
        <section class="space-y-3 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-4">
          <div class="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h3 class="text-base font-extrabold text-white">
                Lộ trình {{ roadmap.daysPerWeek }} buổi/tuần
              </h3>
              <p class="text-[11px] text-white/45 tabular-nums">
                Tạo lúc {{ formatDateTimeVi(roadmap.createdAt) }}
              </p>
            </div>
            <span
              class="rounded-full border px-2.5 py-0.5 text-[10px] font-bold"
              :class="
                roadmap.generatedSource === 'Gemini'
                  ? 'border-[#c8f135]/35 bg-[#c8f135]/14 text-[#c8f135]'
                  : 'border-white/14 bg-white/[0.06] text-white/75'
              "
            >
              {{ roadmapSourceBadgeLabel }}
            </span>
          </div>

          <p class="text-xs leading-relaxed text-white/80">{{ roadmap.payload.summary }}</p>

          <div
            v-if="roadmap.isUnder18"
            class="rounded-2xl border border-amber-400/35 bg-amber-400/12 p-3 text-xs leading-relaxed text-amber-100"
          >
            <strong class="text-amber-200">Bảo vệ hội viên dưới 18 tuổi (BR-06):</strong> Hệ thống đã ẩn mục tiêu Calo và Macro khỏi lộ trình AI.
          </div>

          <div
            v-else-if="hasRoadmapMacros"
            class="grid grid-cols-2 gap-2"
          >
            <div class="rounded-2xl border border-[#c8f135]/28 bg-[#c8f135]/10 p-3 text-center">
              <p class="text-[10px] font-bold text-[#c8f135]/80 uppercase">Calo</p>
              <p class="mt-0.5 text-sm font-black text-[#c8f135] tabular-nums">
                {{ formatInt(roadmap.payload.targetKcal ?? 0) }} kcal
              </p>
            </div>
            <div class="rounded-2xl border border-[#2bc4ff]/28 bg-[#2bc4ff]/10 p-3 text-center">
              <p class="text-[10px] font-bold text-[#7bd9ff] uppercase">Đạm (Protein)</p>
              <p class="mt-0.5 text-sm font-black text-white tabular-nums">
                {{ formatInt(roadmap.payload.proteinG ?? 0) }} g
              </p>
            </div>
            <div class="rounded-2xl border border-amber-400/28 bg-amber-400/10 p-3 text-center">
              <p class="text-[10px] font-bold text-amber-200 uppercase">Tinh bột (Carb)</p>
              <p class="mt-0.5 text-sm font-black text-white tabular-nums">
                {{ formatInt(roadmap.payload.carbG ?? 0) }} g
              </p>
            </div>
            <div class="rounded-2xl border border-violet-400/28 bg-violet-400/10 p-3 text-center">
              <p class="text-[10px] font-bold text-violet-200 uppercase">Chất béo (Fat)</p>
              <p class="mt-0.5 text-sm font-black text-white tabular-nums">
                {{ formatInt(roadmap.payload.fatG ?? 0) }} g
              </p>
            </div>
          </div>

          <div
            v-if="roadmap.droppedUnsafeExerciseCount > 0"
            class="rounded-2xl border border-[#2bc4ff]/30 bg-[#2bc4ff]/10 px-3.5 py-2.5 text-xs text-[#d4f1ff]"
          >
            Hậu kiểm an toàn đã loại bỏ <strong>{{ roadmap.droppedUnsafeExerciseCount }}</strong> bài không phù hợp/chống chỉ định.
          </div>
        </section>

        <!-- Workout Days -->
        <div class="space-y-3">
          <h3 class="flex items-center gap-2 text-sm font-extrabold text-white">
            <Dumbbell class="h-4 w-4 text-[#c8f135]" aria-hidden="true" />
            <span>Gợi ý lịch tập ({{ roadmap.payload.workoutDays.length }} buổi)</span>
          </h3>

          <section
            v-if="roadmap.payload.workoutDays.length === 0"
            class="rounded-[1.6rem] border border-white/8 bg-[#14181e] p-4 text-xs text-white/65"
          >
            Chưa có bài tập khả dụng sau khi lọc chấn thương và thiết bị. Vui lòng trao đổi với PT.
          </section>

          <section
            v-for="day in roadmap.payload.workoutDays"
            :key="day.dayIndex"
            class="space-y-2.5 rounded-[1.6rem] border border-white/8 bg-[#14181e] p-4"
          >
            <div class="flex items-center justify-between gap-2">
              <h4 class="text-sm font-extrabold text-white">
                Ngày {{ day.dayIndex }} — {{ day.focus }}
              </h4>
              <span class="rounded-full bg-white/[0.08] px-2.5 py-0.5 text-[10px] font-bold text-white/75 tabular-nums">
                {{ day.exercises.length }} bài
              </span>
            </div>

            <ul class="divide-y divide-white/8">
              <li
                v-for="ex in day.exercises"
                :key="`${day.dayIndex}-${ex.exerciseId}`"
                class="space-y-1 py-2.5 first:pt-0 last:pb-0 text-xs"
              >
                <div class="flex flex-wrap items-center justify-between gap-1.5">
                  <span class="font-bold text-white">{{ ex.exerciseName }}</span>
                  <span class="rounded-full bg-white/[0.06] px-2 py-0.5 text-[10px] font-semibold text-white/65">
                    {{ ex.primaryMuscleLabel }}
                  </span>
                </div>
                <p class="text-white/65 tabular-nums">
                  <strong class="text-[#c8f135]">{{ ex.sets }} hiệp × {{ ex.reps }} reps</strong> · Nghỉ {{ ex.restSeconds }}s
                </p>
                <p v-if="ex.note" class="text-white/50">{{ ex.note }}</p>
              </li>
            </ul>
          </section>
        </div>

        <!-- Meal Suggestions -->
        <section class="space-y-3 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-4">
          <h3 class="flex items-center gap-2 text-sm font-extrabold text-white">
            <Utensils class="h-4 w-4 text-[#c8f135]" aria-hidden="true" />
            <span>Gợi ý thực đơn ({{ roadmap.payload.mealSuggestions.length }} món)</span>
          </h3>

          <p v-if="roadmap.payload.mealSuggestions.length === 0" class="text-xs text-white/55">
            Chưa có gợi ý món ăn trong lộ trình này.
          </p>

          <ul v-else class="divide-y divide-white/8">
            <li
              v-for="(meal, idx) in roadmap.payload.mealSuggestions"
              :key="`${meal.mealType}-${meal.foodId}-${idx}`"
              class="space-y-1 py-2.5 first:pt-0 last:pb-0 text-xs"
            >
              <div class="flex flex-wrap items-center gap-1.5">
                <span
                  class="rounded-full border px-2 py-0.5 text-[10px] font-bold"
                  :class="
                    isSnackMealType(meal.mealType)
                      ? 'border-amber-400/35 bg-amber-400/14 text-amber-200'
                      : 'border-white/12 bg-white/[0.06] text-white/75'
                  "
                >
                  {{ meal.mealTypeLabel }}
                </span>
                <span class="font-bold text-white">{{ meal.foodName }}</span>
              </div>
              <p class="text-white/60 tabular-nums">
                Khẩu phần: <strong class="text-white">{{ formatDecimal(meal.servings) }} × {{ meal.servingUnit }}</strong>
              </p>
              <p v-if="meal.note" class="text-white/50">{{ meal.note }}</p>
            </li>
          </ul>
        </section>
      </template>
    </div>

    <!-- TAB 3: TRỢ LÝ AI -->
    <div v-else class="space-y-4">
      <!-- Permanent fixed compliance header (BR-37) -->
      <div
        class="space-y-2.5 rounded-[1.6rem] border border-amber-400/35 bg-amber-400/12 p-4 text-xs text-amber-100"
        role="note"
        aria-label="Thông báo tuân thủ AI và miễn trừ trách nhiệm y khoa"
      >
        <div class="flex flex-wrap items-center justify-between gap-2">
          <span class="inline-flex items-center gap-1 rounded-full border border-amber-400/40 bg-amber-400/18 px-2.5 py-0.5 text-[10px] font-bold text-amber-200">
            <Bot class="h-3 w-3" aria-hidden="true" />
            <span>Trợ lý AI tự động</span>
          </span>
          <span
            class="inline-flex items-center gap-1 rounded-full border px-2.5 py-0.5 text-[10px] font-bold"
            :class="
              isPublicChatTier
                ? 'border-white/14 bg-black/25 text-white/80'
                : 'border-[#c8f135]/40 bg-[#c8f135]/14 text-[#c8f135]'
            "
          >
            <Lock v-if="isPublicChatTier" class="h-3 w-3" aria-hidden="true" />
            <span>{{ chatTierLabel }}</span>
          </span>
        </div>

        <p class="leading-relaxed text-amber-100/90">
          {{ chatDisclosureVi }} {{ chatDisclaimerVi }}
        </p>
        <p class="leading-relaxed text-amber-100/85">{{ chatEscalationHintVi }}</p>

        <div class="flex flex-wrap items-center gap-2 pt-0.5">
          <RouterLink
            to="/member/chat"
            class="inline-flex min-h-10 items-center gap-1.5 rounded-full border border-amber-300/40 bg-black/25 px-4 text-xs font-extrabold text-amber-200 hover:bg-black/40"
          >
            <UserCheck class="h-3.5 w-3.5" aria-hidden="true" />
            <span>Chuyển sang PT</span>
          </RouterLink>
          <RouterLink
            v-if="isPublicChatTier"
            to="/member/plans"
            class="inline-flex min-h-10 items-center text-xs font-bold text-[#c8f135] underline underline-offset-2"
          >
            Mở khóa kho đầy đủ ›
          </RouterLink>
        </div>
      </div>

      <div
        v-if="chatError"
        role="alert"
        class="rounded-2xl border border-rose-400/35 bg-rose-500/14 px-4 py-3 text-xs text-rose-200"
      >
        {{ chatError }}
      </div>

      <section class="overflow-hidden rounded-[1.8rem] border border-white/8 bg-[#14181e]">
        <div class="flex items-center justify-between gap-2 border-b border-white/8 px-4 py-3">
          <div>
            <h2 class="text-sm font-extrabold text-white">Hỏi đáp trợ lý AI</h2>
            <p class="text-[11px] text-white/45">Phân quyền theo gói · 0% PII</p>
          </div>
          <button
            type="button"
            class="flex h-10 w-10 cursor-pointer items-center justify-center rounded-full border border-white/12 bg-white/[0.05] text-white/75 hover:text-white disabled:opacity-45"
            aria-label="Tải lại lịch sử trò chuyện"
            :disabled="isLoadingChat || isSendingChat"
            @click="loadChatHistory"
          >
            <RefreshCw
              :class="['h-4 w-4', isLoadingChat ? 'animate-spin' : '']"
              aria-hidden="true"
            />
          </button>
        </div>

        <!-- Message List -->
        <div
          ref="chatScrollRef"
          class="max-h-[26rem] min-h-[16rem] space-y-3 overflow-y-auto overscroll-contain bg-[#0e1217] p-3.5"
          aria-live="polite"
        >
          <div v-if="chatHasMore" class="flex justify-center pb-1">
            <button
              type="button"
              class="inline-flex min-h-9 cursor-pointer items-center gap-1.5 rounded-full border border-white/14 bg-[#161b22] px-3.5 text-xs font-bold text-white/80 disabled:opacity-50"
              :disabled="isLoadingOlderChat"
              @click="loadOlderChatMessages"
            >
              <Loader2
                v-if="isLoadingOlderChat"
                class="h-3.5 w-3.5 animate-spin"
                aria-hidden="true"
              />
              <span>Tải thêm 20 tin cũ hơn</span>
            </button>
          </div>

          <div
            v-if="isLoadingChat && chatMessages.length === 0"
            class="flex items-center justify-center gap-2 py-12 text-xs text-white/55"
          >
            <Loader2 class="h-5 w-5 animate-spin text-[#c8f135]" aria-hidden="true" />
            <span>Đang tải lịch sử hội thoại...</span>
          </div>

          <div
            v-else-if="chatMessages.length === 0"
            class="space-y-3 py-6 text-center"
          >
            <Bot class="mx-auto h-8 w-8 text-white/35" aria-hidden="true" />
            <div class="space-y-1">
              <p class="text-sm font-extrabold text-white">Đặt câu hỏi cho trợ lý AI</p>
              <p class="mx-auto max-w-xs text-xs leading-relaxed text-white/55">
                Hỏi về giờ mở cửa, thanh toán, cài đặt PWA{{
                  isPublicChatTier ? '.' : ', hủy lịch PT, bảo lưu hoặc chuỗi Streak.'
                }}
              </p>
            </div>
            <div class="flex flex-wrap justify-center gap-1.5 pt-1">
              <button
                v-for="suggestion in CHAT_SUGGESTIONS"
                :key="suggestion"
                type="button"
                class="min-h-9 cursor-pointer rounded-full border border-white/14 bg-[#161b22] px-3 py-1.5 text-[11px] font-bold text-white/80 transition hover:border-[#c8f135]/50 hover:text-[#c8f135]"
                :disabled="isSendingChat"
                @click="handleSendChat(suggestion)"
              >
                {{ suggestion }}
              </button>
            </div>
          </div>

          <div
            v-for="msg in chatMessages"
            :key="msg.id"
            :class="[
              'flex flex-col gap-1',
              msg.sender === 'User' ? 'items-end' : 'items-start',
            ]"
          >
            <div
              :class="[
                'max-w-[88%] space-y-2 rounded-2xl px-3.5 py-2.5 text-sm leading-relaxed whitespace-pre-wrap',
                msg.sender === 'User'
                  ? 'rounded-br-sm bg-[#c8f135] font-medium text-[#0b0e11]'
                  : 'rounded-bl-sm border border-white/10 bg-[#1a212b] text-white/95',
              ]"
            >
              <div
                v-if="msg.sender === 'Assistant' && (msg.isFallback || msg.isMedicalRefusal)"
                class="flex flex-wrap items-center gap-1.5"
              >
                <span
                  v-if="msg.isMedicalRefusal"
                  class="inline-flex items-center gap-1 rounded-full border border-rose-400/35 bg-rose-500/16 px-2 py-0.5 text-[10px] font-bold text-rose-200"
                >
                  <ShieldAlert class="h-3 w-3" aria-hidden="true" />
                  <span>Từ chối y khoa</span>
                </span>
                <span
                  v-else-if="msg.isFallback"
                  class="rounded-full border border-amber-400/35 bg-amber-400/14 px-2 py-0.5 text-[10px] font-bold text-amber-200"
                >
                  Dự phòng nội bộ
                </span>
              </div>

              <p>{{ msg.content }}</p>

              <div
                v-if="msg.sender === 'Assistant' && getMatchedDocTitles(msg.id).length > 0"
                class="flex flex-wrap items-center gap-1 border-t border-white/10 pt-2"
              >
                <span class="text-[10px] font-semibold text-white/45">Nguồn:</span>
                <span
                  v-for="title in getMatchedDocTitles(msg.id)"
                  :key="`${msg.id}-${title}`"
                  class="rounded-md bg-white/[0.08] px-2 py-0.5 text-[10px] font-semibold text-white/80"
                >
                  {{ title }}
                </span>
              </div>
            </div>

            <span class="px-1 text-[10px] text-white/40 tabular-nums">
              {{ formatTimeVi(msg.createdAt) }}
            </span>
          </div>

          <div v-if="isSendingChat" class="flex items-start">
            <div class="inline-flex items-center gap-2 rounded-2xl rounded-bl-sm border border-white/10 bg-[#1a212b] px-3.5 py-2.5 text-xs text-white/75">
              <Loader2 class="h-3.5 w-3.5 animate-spin text-[#c8f135]" aria-hidden="true" />
              <span>Trợ lý AI đang trả lời...</span>
            </div>
          </div>
        </div>

        <!-- Composer -->
        <div class="border-t border-white/8 bg-[#14181e] p-3">
          <form class="flex items-center gap-2" @submit.prevent="handleSendChat()">
            <label for="ai-chat-input" class="sr-only">Nhập câu hỏi cho trợ lý AI</label>
            <input
              id="ai-chat-input"
              v-model="chatQuestion"
              type="text"
              maxlength="1000"
              placeholder="Nhập câu hỏi về phòng tập, gói tập..."
              class="min-h-11 min-w-0 flex-1 rounded-full border border-white/12 bg-[#0f1318] px-4 text-base text-white placeholder:text-white/40 focus:border-[#c8f135] focus:outline-none"
              :disabled="isSendingChat"
            />
            <button
              type="submit"
              class="flex h-11 w-11 shrink-0 cursor-pointer items-center justify-center rounded-full bg-[#c8f135] text-[#0b0e11] transition hover:bg-[#d5f94e] disabled:opacity-40"
              aria-label="Gửi câu hỏi"
              :disabled="isSendingChat || !chatQuestion.trim()"
            >
              <Loader2 v-if="isSendingChat" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <Send v-else class="h-4 w-4" aria-hidden="true" />
            </button>
          </form>
        </div>
      </section>
    </div>
  </div>
</template>
