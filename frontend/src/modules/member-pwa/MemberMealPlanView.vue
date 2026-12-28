<script setup lang="ts">
import {
  ArrowLeft,
  ArrowLeftRight,
  Bell,
  BellOff,
  Camera,
  Check,
  ChevronRight,
  Info,
  Loader2,
  Minus,
  MoreHorizontal,
  Plus,
  RotateCcw,
  ShieldAlert,
  Smartphone,
  Trash2,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import { compressMealPhoto, type CompressedImageResult } from '@/platform/imageCompress'
import {
  getPushCapability,
  requestNotificationPermission,
  type PushCapability,
} from '@/platform/push'
import { isStandalone, registerServiceWorker, requestContextualInstallPrompt } from '@/platform/pwa'
import {
  listFoodItemsApi,
  resolveFoodImageUrl,
  type FoodItemDto,
} from '@/services/exerciseApi'
import {
  addWaterIntakeApi,
  dispatchWaterReminderTestApi,
  getWaterSummaryApi,
  undoWaterIntakeApi,
  updateWaterReminderApi,
  uploadMealPhotoApi,
  type DailyWaterSummaryDto,
} from '@/services/memberPwaApi'
import {
  arrayBufferToBase64,
  getVapidPublicKeyApi,
  savePushSubscriptionApi,
  urlBase64ToUint8Array,
} from '@/services/notificationApi'
import {
  deleteIntakeApi,
  getDailySummaryApi,
  getTodayVietnamDateIso,
  isSnackMealType,
  logIntakeApi,
  updateIntakeApi,
  updateTodayDayTypeApi,
  type DailyNutritionSummaryDto,
  type MealType,
  type SnackMealType,
} from '@/services/nutritionApi'
import { TOAST_KINDS, useAppStore } from '@/stores/app'
import { useAuthStore } from '@/stores/auth'
import MemberBottomSheet from './components/MemberBottomSheet.vue'
import MemberNotificationButton from './components/MemberNotificationButton.vue'
import SegmentedRingGauge from './components/SegmentedRingGauge.vue'

interface PlannedMealEntry {
  uid: string
  foodId: string
  foodCode: string
  servings: number
}

interface StoredDailyMealPlan {
  activeSnacks: SnackMealType[]
  drafts: Partial<Record<MealType, PlannedMealEntry[]>>
}

interface MealSlotItem {
  key: string
  logId: string | null
  draftUid: string | null
  foodId: string
  foodCode: string
  foodName: string
  servingUnit: string
  imageUrl: string | null
  servings: number
  kcal: number
  proteinG: number
  carbG: number
  fatG: number
}

interface MealCardSlot {
  mealType: MealType
  headerVi: string
  sheetHeaderVi: string
  chipLabelVi: string
  fallbackEmoji: string
  isSnack: boolean
  isEaten: boolean
  items: MealSlotItem[]
  imageUrl: string | null
  servingLabel: string
  displayName: string
  displayKcal: number
  totalProteinG: number
  totalCarbG: number
  totalFatG: number
}

type DetailPickerMode =
  | null
  | { type: 'add' }
  | {
      type: 'replace'
      itemKey: string
      logId: string | null
      draftUid: string | null
      servings: number
    }

const OFFLINE_VIETNAMESE_FOOD_DEFAULTS: ReadonlyArray<FoodItemDto> = [
  {
    id: 'offline-pho-bo-tai',
    code: 'FOOD-PHO-BO-TAI',
    name: 'Phở bò tái nạm nước trong',
    servingUnit: '1 tô vừa (500ml)',
    calories: 430,
    proteinG: 26,
    carbG: 56,
    fatG: 10.5,
    mealTags: ['breakfast', 'lunch'],
    isSnackAllowed: false,
    isActive: true,
    createdAt: '',
    imageUrl: '/images/foods/food-pho-bo-tai.jpg',
  },
  {
    id: 'offline-com-trang',
    code: 'FOOD-COM-TRANG',
    name: 'Cơm tấm sườn nướng nạc bì đồ chua',
    servingUnit: '1 dĩa vừa',
    calories: 560,
    proteinG: 34,
    carbG: 68,
    fatG: 15.5,
    mealTags: ['lunch'],
    isSnackAllowed: false,
    isActive: true,
    createdAt: '',
    imageUrl: '/images/foods/food-com-trang.jpg',
  },
  {
    id: 'offline-khoai-lang-luoc',
    code: 'FOOD-KHOAI-LANG-LUOC',
    name: 'Khoai lang mật luộc',
    servingUnit: '1 củ vừa (160g)',
    calories: 140,
    proteinG: 2.5,
    carbG: 32,
    fatG: 0.3,
    mealTags: ['breakfast', 'snack'],
    isSnackAllowed: true,
    isActive: true,
    createdAt: '',
    imageUrl: '/images/foods/food-khoai-lang-luoc.jpg',
  },
  {
    id: 'offline-ca-hoi-ap-chao',
    code: 'FOOD-CA-HOI-AP-CHAO',
    name: 'Cá diêu hồng hấp gừng hành rau luộc',
    servingUnit: '1 phần (250g)',
    calories: 260,
    proteinG: 32,
    carbG: 6,
    fatG: 11,
    mealTags: ['lunch', 'dinner'],
    isSnackAllowed: false,
    isActive: true,
    createdAt: '',
    imageUrl: '/images/foods/food-ca-hoi-ap-chao.jpg',
  },
]

const route = useRoute()
const appStore = useAppStore()
const authStore = useAuthStore()

const summary = ref<DailyNutritionSummaryDto | null>(null)
const water = ref<DailyWaterSummaryDto | null>(null)
const foods = ref<FoodItemDto[]>([])
const loading = ref(false)

// Quản lý tối đa 3 bữa phụ (Phụ sáng, Phụ chiều, Phụ tối) & danh sách món dự kiến theo ngày
const activeSnackSlots = ref<SnackMealType[]>(['Snack'])
const plannedDrafts = ref<Partial<Record<MealType, PlannedMealEntry[]>>>({})

// Bottom sheets
const waterSheetOpen = ref(false)
const reminderSheetOpen = ref(false)
const sourcesSheetOpen = ref(false)
const menuSheetOpen = ref(false)
const swapMealSlot = ref<MealType | null>(null)
const detailMealSlot = ref<MealType | null>(null)
const detailPickerMode = ref<DetailPickerMode>(null)
const detailPickerSearch = ref('')
const detailPickerServings = ref('1')
const mealPhotoSheetOpen = ref(false)

// Camera capture="environment" + client compression state
const cameraInputRef = ref<HTMLInputElement | null>(null)
const compressingPhoto = ref(false)
const uploadingPhoto = ref(false)
const compressedPhoto = ref<CompressedImageResult | null>(null)
const photoMealType = ref<MealType>('Lunch')
const photoSelectedFoodId = ref<string>('')

// Food swapper state
const foodSearchQuery = ref('')
const swapServings = ref('1')
const busyMealType = ref<MealType | null>(null)
const waterBusy = ref(false)
const customWaterMlInput = ref('150')
const brokenFoodImages = ref<Record<string, boolean>>({})

// Web Push Water Reminder state (4 explicit states!)
const pushCapability = ref<PushCapability>(getPushCapability())
const standalone = ref<boolean>(isStandalone())
const pushSubscribed = ref<boolean>(false)
const reminderInterval = ref<number>(90)
const reminderBusy = ref(false)
const reminderStatusNote = ref('')

const todaySubheader = computed(() => {
  const now = new Date()
  const weekday = new Intl.DateTimeFormat('vi-VN', {
    timeZone: 'Asia/Ho_Chi_Minh',
    weekday: 'short',
  }).format(now)
  const dm = new Intl.DateTimeFormat('vi-VN', {
    timeZone: 'Asia/Ho_Chi_Minh',
    day: '2-digit',
    month: '2-digit',
  }).format(now)
  return `HÔM NAY · ${weekday} ${dm}`.toUpperCase()
})

const isUnder18 = computed(() => Boolean(summary.value?.target?.isUnder18))
const hasAdultTarget = computed(
  () => !isUnder18.value && (summary.value?.target?.targetKcal ?? 0) > 0,
)
const kcalActual = computed(() => Math.round(summary.value?.totals.totalKcal ?? 0))
const kcalTarget = computed(() => Math.round(summary.value?.target?.targetKcal ?? 0))
const proteinActual = computed(() => Math.round(summary.value?.totals.totalProteinG ?? 0))
const proteinTarget = computed(() => Math.round(summary.value?.target?.proteinG ?? 0))
const carbActual = computed(() => Math.round(summary.value?.totals.totalCarbG ?? 0))
const carbTarget = computed(() => Math.round(summary.value?.target?.carbG ?? 0))
const fatActual = computed(() => Math.round(summary.value?.totals.totalFatG ?? 0))
const fatTarget = computed(() => Math.round(summary.value?.target?.fatG ?? 0))

const goalPillText = computed(() => {
  const g = summary.value?.target?.goalSnapshot
  if (g === 'GainMuscle') return 'Tăng cơ · +0,3 kg/tuần ›'
  if (g === 'LoseFat') return 'Giảm mỡ · −0,4 kg/tuần ›'
  return 'Duy trì vóc dáng ›'
})

/**
 * Định dạng Lít chính xác tuyệt đối từ ml (tối đa 3 chữ số thập phân, KHÔNG làm tròn 0,25 -> 0,3 hay 2,65 -> 2,7).
 */
function formatExactLitersVi(ml: number): string {
  return new Intl.NumberFormat('vi-VN', {
    minimumFractionDigits: 0,
    maximumFractionDigits: 3,
  }).format(ml / 1000)
}

const waterConsumedMl = computed(() => water.value?.consumedMl ?? 0)

const waterTargetMl = computed(
  () => water.value?.targetMl ?? summary.value?.target?.waterMl ?? 2900,
)

const waterRemainingMl = computed(() =>
  Math.max(0, waterTargetMl.value - waterConsumedMl.value),
)

const waterConsumedLiters = computed(() => formatExactLitersVi(waterConsumedMl.value))

const waterTargetLiters = computed(() => formatExactLitersVi(waterTargetMl.value))

const waterRemainingLiters = computed(() => formatExactLitersVi(waterRemainingMl.value))

/**
 * 4 trạng thái bắt buộc cho Nhắc uống Web Push:
 * 1) not-installed: Chưa cài app lên màn hình chính
 * 2) permission-denied: Đã từ chối quyền thông báo
 * 3) permission-default: Chưa cấp quyền (chỉ xin khi bấm nút!)
 * 4) ready: Đã cấp quyền / sẵn sàng bật-tắt nhắc uống từ server
 */
const pushUiState = computed<'not-installed' | 'permission-denied' | 'permission-default' | 'ready'>(
  () => {
    if (!standalone.value && pushCapability.value.iosRequiresStandalone) {
      return 'not-installed'
    }
    if (pushCapability.value.permission === 'denied') {
      return 'permission-denied'
    }
    if (pushCapability.value.permission === 'granted') {
      return 'ready'
    }
    if (!standalone.value) {
      return 'not-installed'
    }
    return 'permission-default'
  },
)

const ALL_MEAL_DEFS: ReadonlyArray<{
  mealType: MealType
  headerVi: string
  sheetHeaderVi: string
  chipLabelVi: string
  fallbackEmoji: string
  isSnack: boolean
}> = [
  {
    mealType: 'Breakfast',
    headerVi: 'SÁNG',
    sheetHeaderVi: 'BỮA SÁNG',
    chipLabelVi: 'Bữa sáng',
    fallbackEmoji: '🍜',
    isSnack: false,
  },
  {
    mealType: 'MorningSnack',
    headerVi: 'PHỤ SÁNG',
    sheetHeaderVi: 'PHỤ SÁNG',
    chipLabelVi: 'Phụ sáng',
    fallbackEmoji: '🥣',
    isSnack: true,
  },
  {
    mealType: 'Lunch',
    headerVi: 'TRƯA',
    sheetHeaderVi: 'BỮA TRƯA',
    chipLabelVi: 'Bữa trưa',
    fallbackEmoji: '🍛',
    isSnack: false,
  },
  {
    mealType: 'Snack',
    headerVi: 'PHỤ CHIỀU',
    sheetHeaderVi: 'PHỤ CHIỀU',
    chipLabelVi: 'Phụ chiều',
    fallbackEmoji: '🍠',
    isSnack: true,
  },
  {
    mealType: 'Dinner',
    headerVi: 'TỐI',
    sheetHeaderVi: 'BỮA TỐI',
    chipLabelVi: 'Bữa tối',
    fallbackEmoji: '🐟',
    isSnack: false,
  },
  {
    mealType: 'EveningSnack',
    headerVi: 'PHỤ TỐI',
    sheetHeaderVi: 'PHỤ TỐI',
    chipLabelVi: 'Phụ tối',
    fallbackEmoji: '🥛',
    isSnack: true,
  },
]

const MAX_SNACK_SLOTS = 3

const mealSlotTagMap: Record<MealType, string> = {
  Breakfast: 'breakfast',
  MorningSnack: 'snack',
  Lunch: 'lunch',
  Snack: 'snack',
  Dinner: 'dinner',
  EveningSnack: 'snack',
}

const preferredDefaultCodeBySlot: Record<MealType, string> = {
  Breakfast: 'FOOD-PHO-BO-TAI',
  MorningSnack: 'FOOD-EC-SUA-CHUA-GRANOLA',
  Lunch: 'FOOD-COM-TRANG',
  Snack: 'FOOD-KHOAI-LANG-LUOC',
  Dinner: 'FOOD-CA-HOI-AP-CHAO',
  EveningSnack: 'FOOD-SN-PHOMAI-COTTAGE-DAU',
}

function getMealPlanStorageKey(): string {
  const uid = authStore.user?.id || 'guest'
  const dateIso = summary.value?.date || getTodayVietnamDateIso()
  return `sf:member-meal-plan:v2:${uid}:${dateIso}`
}

function makeDraftUid(): string {
  return `draft-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`
}

function isValidSnackMealType(v: unknown): v is SnackMealType {
  return v === 'MorningSnack' || v === 'Snack' || v === 'EveningSnack'
}

function loadStoredMealPlan(): void {
  if (typeof window === 'undefined') return
  try {
    const raw = window.localStorage.getItem(getMealPlanStorageKey())
    if (!raw) return
    const parsed = JSON.parse(raw) as Partial<StoredDailyMealPlan>
    if (Array.isArray(parsed.activeSnacks)) {
      const unique = Array.from(new Set(parsed.activeSnacks.filter(isValidSnackMealType))).slice(
        0,
        MAX_SNACK_SLOTS,
      )
      activeSnackSlots.value = unique
    }
    if (parsed.drafts && typeof parsed.drafts === 'object') {
      plannedDrafts.value = parsed.drafts
    }
  } catch {
    // Bỏ qua nếu bộ nhớ cục bộ không đọc được
  }
}

function persistStoredMealPlan(): void {
  if (typeof window === 'undefined') return
  try {
    const payload: StoredDailyMealPlan = {
      activeSnacks: activeSnackSlots.value.slice(0, MAX_SNACK_SLOTS),
      drafts: plannedDrafts.value,
    }
    window.localStorage.setItem(getMealPlanStorageKey(), JSON.stringify(payload))
  } catch {
    // Bỏ qua lỗi quota localStorage
  }
}

function syncActiveSnacksFromLogs(): void {
  const logs = summary.value?.intakeLogs ?? []
  const next = new Set<SnackMealType>(activeSnackSlots.value)
  for (const log of logs) {
    if (isValidSnackMealType(log.mealType) && next.size < MAX_SNACK_SLOTS) {
      next.add(log.mealType)
    }
  }
  const ordered = (['MorningSnack', 'Snack', 'EveningSnack'] as const).filter((s) => next.has(s))
  if (ordered.join(',') !== activeSnackSlots.value.join(',')) {
    activeSnackSlots.value = ordered
    persistStoredMealPlan()
  }
}

function getFoodPhoto(code: string | null | undefined, rawUrl?: string | null): string | null {
  const resolved = resolveFoodImageUrl(code, rawUrl)
  if (!resolved) return null
  return brokenFoodImages.value[resolved] ? null : resolved
}

function markFoodImageBroken(url: string | null): void {
  if (!url) return
  brokenFoodImages.value = { ...brokenFoodImages.value, [url]: true }
}

function roundMacro(val: number): number {
  return Math.round(val * 10) / 10
}

function formatServingsVi(servings: number): string {
  return new Intl.NumberFormat('vi-VN', {
    minimumFractionDigits: 0,
    maximumFractionDigits: 2,
  }).format(servings)
}

function resolveCatalogFood(
  catalog: ReadonlyArray<FoodItemDto>,
  foodById: Map<string, FoodItemDto>,
  foodByCode: Map<string, FoodItemDto>,
  foodId: string,
  foodCode: string,
): FoodItemDto | null {
  return (
    foodById.get(foodId) ??
    (foodCode ? foodByCode.get(foodCode.toUpperCase()) : undefined) ??
    catalog[0] ??
    null
  )
}

const availableSnackSlotsToAdd = computed(() =>
  ALL_MEAL_DEFS.filter(
    (def) => def.isSnack && !activeSnackSlots.value.includes(def.mealType as SnackMealType),
  ),
)

const activeMealDefs = computed(() =>
  ALL_MEAL_DEFS.filter(
    (def) => !def.isSnack || activeSnackSlots.value.includes(def.mealType as SnackMealType),
  ),
)

const mealSlots = computed<MealCardSlot[]>(() => {
  const logs = summary.value?.intakeLogs ?? []
  const catalog = foods.value.length > 0 ? foods.value : OFFLINE_VIETNAMESE_FOOD_DEFAULTS
  const foodByCode = new Map(catalog.map((f) => [f.code.toUpperCase(), f]))
  const foodById = new Map(catalog.map((f) => [f.id, f]))
  const usedSuggestedCodes = new Set<string>()

  for (const log of logs) {
    if (log.foodCode) usedSuggestedCodes.add(log.foodCode.toUpperCase())
  }
  for (const entries of Object.values(plannedDrafts.value)) {
    for (const entry of entries ?? []) {
      if (entry.foodCode) usedSuggestedCodes.add(entry.foodCode.toUpperCase())
    }
  }

  return activeMealDefs.value.map((d) => {
    const slotLogs = logs
      .filter((l) => l.mealType === d.mealType)
      .slice()
      .sort((a, b) => a.loggedAt.localeCompare(b.loggedAt))

    if (slotLogs.length > 0) {
      const items: MealSlotItem[] = slotLogs.map((log) => {
        const matched =
          foodById.get(log.foodItemId) ??
          (log.foodCode ? foodByCode.get(log.foodCode.toUpperCase()) : undefined)
        const code = log.foodCode || matched?.code || ''
        return {
          key: `log-${log.id}`,
          logId: log.id,
          draftUid: null,
          foodId: log.foodItemId,
          foodCode: code,
          foodName: log.foodName,
          servingUnit: log.servingUnit,
          imageUrl: getFoodPhoto(code, log.foodImageUrl ?? matched?.imageUrl),
          servings: log.servings,
          kcal: roundMacro(log.kcal),
          proteinG: roundMacro(log.proteinG),
          carbG: roundMacro(log.carbG),
          fatG: roundMacro(log.fatG),
        }
      })

      const totalKcal = Math.round(items.reduce((s, x) => s + x.kcal, 0))
      const totalProteinG = Math.round(items.reduce((s, x) => s + x.proteinG, 0))
      const totalCarbG = Math.round(items.reduce((s, x) => s + x.carbG, 0))
      const totalFatG = Math.round(items.reduce((s, x) => s + x.fatG, 0))
      const first = items[0]

      return {
        ...d,
        isEaten: true,
        items,
        imageUrl: first?.imageUrl ?? null,
        displayName: items.map((x) => x.foodName).join(' + '),
        servingLabel:
          items.length === 1 && first
            ? `${formatServingsVi(first.servings)} × ${first.servingUnit}`
            : `${items.length} món đã ăn`,
        displayKcal: totalKcal,
        totalProteinG,
        totalCarbG,
        totalFatG,
      }
    }

    // Chưa đánh dấu "Đã ăn": dùng bản nháp người dùng đã tùy chỉnh hoặc 1 món gợi ý mặc định
    const storedDraft = plannedDrafts.value[d.mealType]
    let draftEntries: PlannedMealEntry[]

    if (storedDraft !== undefined) {
      draftEntries = storedDraft
    } else {
      const expectedTag = mealSlotTagMap[d.mealType]
      const taggedPool = catalog.filter((f) => {
        if (d.isSnack && !f.isSnackAllowed) return false
        return f.mealTags.some((t) => t.toLowerCase() === expectedTag)
      })
      const pool =
        taggedPool.length > 0
          ? taggedPool
          : d.isSnack
            ? catalog.filter((f) => f.isSnackAllowed)
            : catalog

      const preferredCode = preferredDefaultCodeBySlot[d.mealType]
      const preferredCandidate = pool.find(
        (f) =>
          f.code.toUpperCase() === preferredCode && !usedSuggestedCodes.has(f.code.toUpperCase()),
      )
      const fallbackFood =
        preferredCandidate ??
        pool.find((f) => !usedSuggestedCodes.has(f.code.toUpperCase())) ??
        pool[0] ??
        catalog[0] ??
        null

      if (fallbackFood) {
        usedSuggestedCodes.add(fallbackFood.code.toUpperCase())
        draftEntries = [
          {
            uid: `default-${d.mealType}`,
            foodId: fallbackFood.id,
            foodCode: fallbackFood.code,
            servings: 1,
          },
        ]
      } else {
        draftEntries = []
      }
    }

    const items: MealSlotItem[] = draftEntries
      .map<MealSlotItem | null>((entry) => {
        const food = resolveCatalogFood(catalog, foodById, foodByCode, entry.foodId, entry.foodCode)
        if (!food) return null
        const servings = Math.round(Math.min(10, Math.max(0.25, entry.servings || 1)) * 100) / 100
        return {
          key: `draft-${entry.uid}`,
          logId: null,
          draftUid: entry.uid,
          foodId: food.id,
          foodCode: food.code,
          foodName: food.name,
          servingUnit: food.servingUnit,
          imageUrl: getFoodPhoto(food.code, food.imageUrl),
          servings,
          kcal: roundMacro(food.calories * servings),
          proteinG: roundMacro(food.proteinG * servings),
          carbG: roundMacro(food.carbG * servings),
          fatG: roundMacro(food.fatG * servings),
        }
      })
      .filter((x): x is MealSlotItem => x !== null)

    const totalKcal = Math.round(items.reduce((s, x) => s + x.kcal, 0))
    const totalProteinG = Math.round(items.reduce((s, x) => s + x.proteinG, 0))
    const totalCarbG = Math.round(items.reduce((s, x) => s + x.carbG, 0))
    const totalFatG = Math.round(items.reduce((s, x) => s + x.fatG, 0))
    const first = items[0]

    return {
      ...d,
      isEaten: false,
      items,
      imageUrl: first?.imageUrl ?? null,
      displayName:
        items.length > 0 ? items.map((x) => x.foodName).join(' + ') : 'Chưa có món — chạm để thêm',
      servingLabel:
        items.length === 0
          ? 'Bấm để chọn món cho bữa này'
          : items.length === 1 && first
            ? `${formatServingsVi(first.servings)} × ${first.servingUnit}`
            : `${items.length} món trong bữa`,
      displayKcal: totalKcal,
      totalProteinG,
      totalCarbG,
      totalFatG,
    }
  })
})

const activeDetailMeal = computed<MealCardSlot | null>(() => {
  if (!detailMealSlot.value) return null
  return mealSlots.value.find((s) => s.mealType === detailMealSlot.value) ?? null
})

const detailMacroBarWidths = computed(() => {
  const meal = activeDetailMeal.value
  if (!meal) return { protein: '0%', carb: '0%', fat: '0%' }
  const pKcal = meal.totalProteinG * 4
  const cKcal = meal.totalCarbG * 4
  const fKcal = meal.totalFatG * 9
  const total = pKcal + cKcal + fKcal
  if (total <= 0) return { protein: '0%', carb: '0%', fat: '0%' }
  return {
    protein: `${(pKcal / total) * 100}%`,
    carb: `${(cKcal / total) * 100}%`,
    fat: `${(fKcal / total) * 100}%`,
  }
})

function filterFoodsForSlot(slot: MealType | null, query: string): FoodItemDto[] {
  const q = query.trim().toLowerCase()
  const expectedTag = slot ? mealSlotTagMap[slot] : ''
  const snackOnly = slot ? isSnackMealType(slot) : false
  const catalog = foods.value.length > 0 ? foods.value : [...OFFLINE_VIETNAMESE_FOOD_DEFAULTS]

  return catalog
    .filter((f) => {
      if (snackOnly && !f.isSnackAllowed) return false
      if (q && !f.name.toLowerCase().includes(q) && !f.servingUnit.toLowerCase().includes(q)) {
        return false
      }
      return true
    })
    .sort((a, b) => {
      const aMatches = expectedTag
        ? a.mealTags.some((t) => t.toLowerCase() === expectedTag)
        : false
      const bMatches = expectedTag
        ? b.mealTags.some((t) => t.toLowerCase() === expectedTag)
        : false
      if (aMatches !== bMatches) return aMatches ? -1 : 1
      return a.name.localeCompare(b.name, 'vi')
    })
}

const filteredSwapFoods = computed(() =>
  filterFoodsForSlot(swapMealSlot.value, foodSearchQuery.value),
)

const filteredDetailPickerFoods = computed(() =>
  filterFoodsForSlot(detailMealSlot.value, detailPickerSearch.value),
)

function barPercent(actual: number, target: number): string {
  if (target <= 0) return '0%'
  return `${Math.min(100, Math.round((actual / target) * 100))}%`
}

function formatNumberVi(n: number): string {
  return new Intl.NumberFormat('vi-VN').format(n)
}

function formatKb(bytes: number): string {
  return `${Math.max(1, Math.round(bytes / 1024))} KB`
}

async function loadData(): Promise<void> {
  loading.value = true
  try {
    const [sumRes, waterRes, foodsRes] = await Promise.all([
      getDailySummaryApi().catch(() => null),
      getWaterSummaryApi().catch(() => null),
      listFoodItemsApi().catch(() => []),
    ])
    if (sumRes) summary.value = sumRes
    if (waterRes) {
      water.value = waterRes
      reminderInterval.value = waterRes.reminder.intervalMinutes || 90
    }
    if (foodsRes.length > 0) {
      foods.value = foodsRes
      if (!photoSelectedFoodId.value && foodsRes[0]) {
        photoSelectedFoodId.value = foodsRes[0].id
      }
    }
    loadStoredMealPlan()
    syncActiveSnacksFromLogs()
  } finally {
    loading.value = false
  }
}

async function handleQuickWater(amountMl: number): Promise<void> {
  waterBusy.value = true
  try {
    water.value = await addWaterIntakeApi(amountMl)
  } catch {
    const cur = water.value?.consumedMl ?? 0
    const tgt = water.value?.targetMl ?? 2900
    const nextConsumed = cur + amountMl
    const fallbackEntry = {
      id: `local-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`,
      amountMl,
      createdAt: new Date().toISOString(),
    }
    water.value = {
      date: water.value?.date ?? new Date().toISOString().slice(0, 10),
      consumedMl: nextConsumed,
      targetMl: tgt,
      remainingMl: Math.max(0, tgt - nextConsumed),
      entries: [fallbackEntry, ...(water.value?.entries ?? [])],
      reminder: water.value?.reminder ?? {
        enabled: false,
        intervalMinutes: 90,
        startHour: 8,
        endHour: 21,
        lastSentAt: null,
        activePushSubscriptionCount: 0,
      },
      sourceNoteVi: '35 ml/kg cân nặng (EFSA / ACSM)',
    }
  } finally {
    waterBusy.value = false
  }
}

async function handleCustomWaterSubmit(): Promise<void> {
  const parsed = Math.trunc(Number(customWaterMlInput.value))
  if (!Number.isFinite(parsed) || parsed < 10 || parsed > 2000) {
    appStore.pushToast({
      kind: TOAST_KINDS.Warning,
      message: 'Nhập lượng nước chính xác từ 10 ml đến 2.000 ml.',
    })
    return
  }
  await handleQuickWater(parsed)
}

async function handleUndoWater(): Promise<void> {
  if (waterBusy.value || waterConsumedMl.value <= 0) return
  waterBusy.value = true
  try {
    water.value = await undoWaterIntakeApi()
  } catch {
    const current = water.value
    if (!current || current.consumedMl <= 0) return
    const [latest, ...restEntries] = current.entries
    const removedMl = latest?.amountMl ?? Math.min(250, current.consumedMl)
    const nextConsumed = Math.max(0, current.consumedMl - removedMl)
    water.value = {
      ...current,
      consumedMl: nextConsumed,
      remainingMl: Math.max(0, current.targetMl - nextConsumed),
      entries: restEntries,
    }
  } finally {
    waterBusy.value = false
  }
}

function ensureDraftListForSlot(slot: MealCardSlot): PlannedMealEntry[] {
  const existing = plannedDrafts.value[slot.mealType]
  if (existing !== undefined) {
    return existing.map((e) => ({ ...e }))
  }
  return slot.items.map((item) => ({
    uid: item.draftUid ?? makeDraftUid(),
    foodId: item.foodId,
    foodCode: item.foodCode,
    servings: item.servings,
  }))
}

function saveDraftListForSlot(mealType: MealType, entries: PlannedMealEntry[]): void {
  plannedDrafts.value = {
    ...plannedDrafts.value,
    [mealType]: entries,
  }
  persistStoredMealPlan()
}

function resolveRealServerFoodId(foodId: string, foodCode: string): string {
  if (!foodId.startsWith('offline-')) return foodId
  const match = foods.value.find((f) => f.code.toUpperCase() === foodCode.toUpperCase())
  return match?.id ?? foodId
}

function addSnackSlot(snackType: SnackMealType): void {
  if (activeSnackSlots.value.includes(snackType)) return
  if (activeSnackSlots.value.length >= MAX_SNACK_SLOTS) {
    appStore.pushToast({
      kind: TOAST_KINDS.Warning,
      message: 'Mỗi ngày chỉ hỗ trợ tối đa 3 bữa phụ (Phụ sáng, Phụ chiều, Phụ tối).',
    })
    return
  }
  const next = new Set<SnackMealType>([...activeSnackSlots.value, snackType])
  activeSnackSlots.value = (['MorningSnack', 'Snack', 'EveningSnack'] as const).filter((s) =>
    next.has(s),
  )
  persistStoredMealPlan()
}

async function removeSnackSlot(slot: MealCardSlot): Promise<void> {
  if (!slot.isSnack) return
  busyMealType.value = slot.mealType
  try {
    const serverLogs = (summary.value?.intakeLogs ?? []).filter((l) => l.mealType === slot.mealType)
    for (const log of serverLogs) {
      await deleteIntakeApi(log.id)
    }
    if (serverLogs.length > 0) {
      summary.value = await getDailySummaryApi()
    }
    activeSnackSlots.value = activeSnackSlots.value.filter((s) => s !== slot.mealType)
    const nextDrafts = { ...plannedDrafts.value }
    delete nextDrafts[slot.mealType]
    plannedDrafts.value = nextDrafts
    persistStoredMealPlan()
    if (detailMealSlot.value === slot.mealType) {
      closeMealDetail()
    }
    appStore.pushToast({
      kind: TOAST_KINDS.Success,
      message: `Đã xoá bữa ${slot.chipLabelVi}.`,
    })
  } catch {
    appStore.pushToast({
      kind: TOAST_KINDS.Warning,
      message: 'Không thể xoá bữa phụ lúc này. Vui lòng thử lại.',
    })
  } finally {
    busyMealType.value = null
  }
}

function openMealDetail(slot: MealCardSlot): void {
  detailPickerMode.value = null
  detailPickerSearch.value = ''
  detailPickerServings.value = '1'
  detailMealSlot.value = slot.mealType
}

function closeMealDetail(): void {
  detailPickerMode.value = null
  detailMealSlot.value = null
}

function openQuickSwap(slot: MealCardSlot): void {
  foodSearchQuery.value = ''
  swapServings.value = String(slot.items[0]?.servings ?? 1)
  swapMealSlot.value = slot.mealType
}

function openDetailAddFood(): void {
  detailPickerSearch.value = ''
  detailPickerServings.value = '1'
  detailPickerMode.value = { type: 'add' }
}

function openDetailReplaceFood(item: MealSlotItem): void {
  detailPickerSearch.value = ''
  detailPickerServings.value = String(item.servings)
  detailPickerMode.value = {
    type: 'replace',
    itemKey: item.key,
    logId: item.logId,
    draftUid: item.draftUid,
    servings: item.servings,
  }
}

async function toggleMealCheck(slot: MealCardSlot): Promise<void> {
  if (!slot.isEaten && slot.items.length === 0) {
    openMealDetail(slot)
    openDetailAddFood()
    appStore.pushToast({
      kind: TOAST_KINDS.Warning,
      message: 'Hãy thêm ít nhất 1 món vào bữa trước khi đánh dấu đã ăn.',
    })
    return
  }

  busyMealType.value = slot.mealType
  try {
    if (slot.isEaten) {
      // Lưu lại danh sách món hiện tại vào bản nháp để không bị mất khi bỏ tích Đã ăn
      saveDraftListForSlot(
        slot.mealType,
        slot.items.map((item) => ({
          uid: makeDraftUid(),
          foodId: item.foodId,
          foodCode: item.foodCode,
          servings: item.servings,
        })),
      )
      const serverLogs = (summary.value?.intakeLogs ?? []).filter(
        (l) => l.mealType === slot.mealType,
      )
      for (const log of serverLogs) {
        await deleteIntakeApi(log.id)
      }
    } else {
      for (const item of slot.items) {
        await logIntakeApi({
          mealType: slot.mealType,
          foodItemId: resolveRealServerFoodId(item.foodId, item.foodCode),
          servings: item.servings,
        })
      }
    }
    summary.value = await getDailySummaryApi()
  } catch {
    appStore.pushToast({
      kind: TOAST_KINDS.Warning,
      message: 'Cần gói hội viên đang hoạt động để lưu nhật ký bữa ăn lên máy chủ.',
    })
  } finally {
    busyMealType.value = null
  }
}

async function adjustItemServings(
  slot: MealCardSlot,
  item: MealSlotItem,
  delta: number,
): Promise<void> {
  const nextServings = Math.round(Math.min(10, Math.max(0.25, item.servings + delta)) * 100) / 100
  if (nextServings === item.servings) return

  if (item.logId) {
    busyMealType.value = slot.mealType
    try {
      await updateIntakeApi(item.logId, { servings: nextServings })
      summary.value = await getDailySummaryApi()
    } catch {
      appStore.pushToast({
        kind: TOAST_KINDS.Warning,
        message: 'Không thể cập nhật khẩu phần lúc này.',
      })
    } finally {
      busyMealType.value = null
    }
    return
  }

  const nextDrafts = ensureDraftListForSlot(slot).map((entry) =>
    entry.uid === item.draftUid ? { ...entry, servings: nextServings } : entry,
  )
  saveDraftListForSlot(slot.mealType, nextDrafts)
}

async function removeMealItem(slot: MealCardSlot, item: MealSlotItem): Promise<void> {
  if (item.logId) {
    busyMealType.value = slot.mealType
    try {
      const remainingCount = slot.items.filter((x) => x.logId !== item.logId).length
      await deleteIntakeApi(item.logId)
      if (remainingCount === 0) {
        saveDraftListForSlot(slot.mealType, [])
      }
      summary.value = await getDailySummaryApi()
    } catch {
      appStore.pushToast({
        kind: TOAST_KINDS.Warning,
        message: 'Không thể xoá món ăn lúc này.',
      })
    } finally {
      busyMealType.value = null
    }
    return
  }

  const nextDrafts = ensureDraftListForSlot(slot).filter((entry) => entry.uid !== item.draftUid)
  saveDraftListForSlot(slot.mealType, nextDrafts)
}

async function pickFoodInDetailSheet(food: FoodItemDto): Promise<void> {
  const slot = activeDetailMeal.value
  const mode = detailPickerMode.value
  if (!slot || !mode) return

  const servings =
    Math.round(Math.min(10, Math.max(0.25, Number.parseFloat(detailPickerServings.value) || 1)) * 100) /
    100

  if (mode.type === 'add') {
    if (slot.isEaten) {
      busyMealType.value = slot.mealType
      try {
        // Bỏ trạng thái "Đã ăn": chuyển toàn bộ món cũ + món vừa thêm về bản nháp để người dùng chủ động tick lại
        const nextDrafts: PlannedMealEntry[] = [
          ...slot.items.map((item) => ({
            uid: makeDraftUid(),
            foodId: item.foodId,
            foodCode: item.foodCode,
            servings: item.servings,
          })),
          {
            uid: makeDraftUid(),
            foodId: food.id,
            foodCode: food.code,
            servings,
          },
        ]
        saveDraftListForSlot(slot.mealType, nextDrafts)

        const serverLogs = (summary.value?.intakeLogs ?? []).filter(
          (l) => l.mealType === slot.mealType,
        )
        for (const log of serverLogs) {
          await deleteIntakeApi(log.id)
        }
        summary.value = await getDailySummaryApi()
        detailPickerMode.value = null
      } catch {
        appStore.pushToast({
          kind: TOAST_KINDS.Warning,
          message: 'Không thể thêm món ăn vào bữa lúc này.',
        })
      } finally {
        busyMealType.value = null
      }
      return
    }

    const nextDrafts = [
      ...ensureDraftListForSlot(slot),
      {
        uid: makeDraftUid(),
        foodId: food.id,
        foodCode: food.code,
        servings,
      },
    ]
    saveDraftListForSlot(slot.mealType, nextDrafts)
    detailPickerMode.value = null
    return
  }

  // mode.type === 'replace'
  if (mode.logId) {
    busyMealType.value = slot.mealType
    try {
      await updateIntakeApi(mode.logId, {
        foodItemId: resolveRealServerFoodId(food.id, food.code),
        servings,
      })
      summary.value = await getDailySummaryApi()
      detailPickerMode.value = null
    } catch {
      appStore.pushToast({
        kind: TOAST_KINDS.Warning,
        message: 'Không thể đổi món ăn lúc này.',
      })
    } finally {
      busyMealType.value = null
    }
    return
  }

  const nextDrafts = ensureDraftListForSlot(slot).map((entry) =>
    entry.uid === mode.draftUid
      ? {
          ...entry,
          foodId: food.id,
          foodCode: food.code,
          servings,
        }
      : entry,
  )
  saveDraftListForSlot(slot.mealType, nextDrafts)
  detailPickerMode.value = null
}

async function selectFoodForSlot(food: FoodItemDto): Promise<void> {
  const slotType = swapMealSlot.value
  if (!slotType) return
  const slot = mealSlots.value.find((s) => s.mealType === slotType)
  const servings =
    Math.round(Math.min(10, Math.max(0.25, Number.parseFloat(swapServings.value) || 1)) * 100) / 100

  if (slot && !slot.isEaten) {
    saveDraftListForSlot(slotType, [
      {
        uid: makeDraftUid(),
        foodId: food.id,
        foodCode: food.code,
        servings,
      },
    ])
    swapMealSlot.value = null
    return
  }

  busyMealType.value = slotType
  try {
    const existing = (summary.value?.intakeLogs ?? []).filter((l) => l.mealType === slotType)
    for (const oldLog of existing) {
      await deleteIntakeApi(oldLog.id)
    }
    await logIntakeApi({
      mealType: slotType,
      foodItemId: resolveRealServerFoodId(food.id, food.code),
      servings,
    })
    summary.value = await getDailySummaryApi()
    swapMealSlot.value = null
  } catch {
    appStore.pushToast({
      kind: TOAST_KINDS.Warning,
      message: 'Không thể cập nhật món ăn lúc này (kiểm tra trạng thái gói hội viên).',
    })
  } finally {
    busyMealType.value = null
  }
}

function triggerMealCamera(): void {
  cameraInputRef.value?.click()
}

async function onMealPhotoPicked(event: Event): Promise<void> {
  const input = event.target as HTMLInputElement
  const rawFile = input.files?.[0]
  input.value = ''
  if (!rawFile) return

  mealPhotoSheetOpen.value = true
  compressingPhoto.value = true
  compressedPhoto.value = null

  try {
    compressedPhoto.value = await compressMealPhoto(rawFile, {
      maxDimension: 1280,
      quality: 0.78,
      mimeType: 'image/jpeg',
    })
  } catch {
    appStore.pushToast({
      kind: TOAST_KINDS.Error,
      message: 'Không thể xử lý nén ảnh bữa ăn.',
    })
    mealPhotoSheetOpen.value = false
  } finally {
    compressingPhoto.value = false
  }
}

async function submitCompressedMealPhoto(): Promise<void> {
  if (!compressedPhoto.value) return
  uploadingPhoto.value = true
  try {
    await uploadMealPhotoApi(compressedPhoto.value.file, photoMealType.value)
    if (photoSelectedFoodId.value) {
      await logIntakeApi({
        mealType: photoMealType.value,
        foodItemId: photoSelectedFoodId.value,
        servings: 1,
      }).catch(() => null)
      summary.value = await getDailySummaryApi().catch(() => summary.value)
    }
    appStore.pushToast({
      kind: TOAST_KINDS.Success,
      title: 'Đã tải lên ảnh bữa ăn đã nén',
      message: `Dung lượng giảm còn ${formatKb(compressedPhoto.value.compressedBytes)}.`,
    })
    mealPhotoSheetOpen.value = false
    compressedPhoto.value = null
  } catch {
    appStore.pushToast({
      kind: TOAST_KINDS.Error,
      message: 'Không thể tải ảnh bữa ăn lên máy chủ. Vui lòng thử lại.',
    })
  } finally {
    uploadingPhoto.value = false
  }
}

async function refreshReminderState(): Promise<void> {
  standalone.value = isStandalone()
  pushCapability.value = getPushCapability()
  if (pushCapability.value.supported && typeof navigator !== 'undefined' && 'serviceWorker' in navigator) {
    try {
      const reg = await navigator.serviceWorker.getRegistration('/')
      const sub = await reg?.pushManager.getSubscription()
      pushSubscribed.value = Boolean(sub)
    } catch {
      pushSubscribed.value = false
    }
  }
}

async function openReminderSheet(): Promise<void> {
  waterSheetOpen.value = false
  reminderStatusNote.value = ''
  await refreshReminderState()
  reminderSheetOpen.value = true
}

/**
 * CHỈ xin quyền Notification & đăng ký Web Push khi người dùng chủ động bấm nút Bật!
 */
async function handleEnableWaterReminderPush(): Promise<void> {
  reminderBusy.value = true
  reminderStatusNote.value = ''

  try {
    standalone.value = isStandalone()
    if (!standalone.value) {
      requestContextualInstallPrompt('reminder-enabled')
    }

    const permission = await requestNotificationPermission()
    await refreshReminderState()

    if (permission !== 'granted') {
      reminderStatusNote.value =
        permission === 'denied'
          ? 'Quyền thông báo đã bị từ chối. Xem hướng dẫn mở khóa bên dưới.'
          : 'Bạn chưa cấp quyền thông báo.'
      return
    }

    // Đăng ký Web Push với máy chủ nếu đã có VAPID key
    if (pushCapability.value.supported && 'serviceWorker' in navigator) {
      const vapid = await getVapidPublicKeyApi().catch(() => ({ publicKey: null, configured: false }))
      if (vapid.configured && vapid.publicKey) {
        const reg =
          (await navigator.serviceWorker.getRegistration('/')) ??
          (await registerServiceWorker()) ??
          (await navigator.serviceWorker.ready)
        const sub = await reg.pushManager.subscribe({
          userVisibleOnly: true,
          applicationServerKey: urlBase64ToUint8Array(vapid.publicKey),
        })
        await savePushSubscriptionApi({
          endpoint: sub.endpoint,
          p256dh: arrayBufferToBase64(sub.getKey('p256dh')),
          auth: arrayBufferToBase64(sub.getKey('auth')),
          userAgent: navigator.userAgent,
        })
        pushSubscribed.value = true
      }
    }

    const updated = await updateWaterReminderApi({
      enabled: true,
      intervalMinutes: reminderInterval.value,
      startHour: 8,
      endHour: 21,
    })
    if (water.value) {
      water.value = { ...water.value, reminder: updated }
    }
    reminderStatusNote.value = 'Đã bật Nhắc uống từ máy chủ!'
  } catch {
    reminderStatusNote.value = 'Không thể lưu cấu hình Nhắc uống lúc này.'
  } finally {
    reminderBusy.value = false
  }
}

async function handleDisableWaterReminder(): Promise<void> {
  reminderBusy.value = true
  try {
    const updated = await updateWaterReminderApi({
      enabled: false,
      intervalMinutes: reminderInterval.value,
      startHour: 8,
      endHour: 21,
    })
    if (water.value) {
      water.value = { ...water.value, reminder: updated }
    }
    reminderStatusNote.value = 'Đã tắt Nhắc uống định kỳ.'
  } finally {
    reminderBusy.value = false
  }
}

async function handleTestServerWaterPush(): Promise<void> {
  reminderBusy.value = true
  try {
    await dispatchWaterReminderTestApi()
    reminderStatusNote.value = 'Máy chủ đã gửi thông báo Nhắc uống thử nghiệm!'
    appStore.pushToast({
      kind: TOAST_KINDS.Success,
      title: 'Nhắc uống từ máy chủ',
      message: 'Đã gửi Web Push & thông báo nhắc uống 250 ml nước.',
    })
  } catch {
    reminderStatusNote.value = 'Không thể gửi thử lúc này.'
  } finally {
    reminderBusy.value = false
  }
}

async function toggleTrainingDay(isTraining: boolean): Promise<void> {
  try {
    await updateTodayDayTypeApi(isTraining)
    summary.value = await getDailySummaryApi()
    menuSheetOpen.value = false
  } catch {
    menuSheetOpen.value = false
  }
}

onMounted(async () => {
  await loadData()
  if (route.query.sheet === 'water') {
    waterSheetOpen.value = true
  }
})
</script>

<template>
  <div class="space-y-5">
    <!-- Input file ẩn dùng capture="environment" theo đúng yêu cầu kỹ thuật -->
    <input
      ref="cameraInputRef"
      type="file"
      accept="image/jpeg,image/png,image/webp,image/*"
      capture="environment"
      class="sr-only"
      @change="onMealPhotoPicked"
    />

  <!-- Top Header (Image #5) -->
    <div class="flex items-start justify-between gap-3 pt-1">
      <div>
        <h1 class="text-3xl font-extrabold tracking-tight text-white">Thực đơn</h1>
        <p class="mt-1 text-xs font-bold tracking-[0.14em] text-white/55 uppercase">
          {{ todaySubheader }}
        </p>
      </div>

      <div class="flex shrink-0 items-center gap-2">
        <MemberNotificationButton />
        <button
          type="button"
          class="flex h-12 w-12 shrink-0 cursor-pointer items-center justify-center rounded-full border border-white/12 bg-[#161b22] text-white transition hover:border-[#c8f135]/50"
          aria-label="Tùy chọn thực đơn và trợ lý AI"
          @click="menuSheetOpen = true"
        >
          <MoreHorizontal class="h-5 w-5" />
        </button>
      </div>
    </div>

    <!-- Thẻ Tổng quan Calo & Macro (Image #5) -->
    <section class="rounded-[1.85rem] border border-white/8 bg-[#14181e] p-5">
      <div v-if="hasAdultTarget" class="flex items-center gap-4">
        <SegmentedRingGauge :value="kcalActual" :max="kcalTarget" :size="126" tone="lime">
          <span class="text-xl font-black text-white tabular-nums">
            {{ formatNumberVi(kcalActual) }}<span class="text-sm font-semibold text-white/60"> /</span>
          </span>
          <span class="mt-0.5 text-[11px] font-medium text-white/60 tabular-nums">
            {{ formatNumberVi(kcalTarget) }} kcal
          </span>
        </SegmentedRingGauge>

        <div class="min-w-0 flex-1 space-y-3.5">
          <div>
            <div class="flex items-baseline justify-between text-xs">
              <span class="font-bold tracking-wider text-white/55 uppercase">ĐẠM</span>
              <span class="font-extrabold text-white tabular-nums">
                {{ proteinActual }} / {{ proteinTarget }}g
              </span>
            </div>
            <div class="mt-1.5 h-2 overflow-hidden rounded-full bg-white/8">
              <div
                class="h-full rounded-full bg-[#ff5c77]"
                :style="{ width: barPercent(proteinActual, proteinTarget) }"
              />
            </div>
          </div>

          <div>
            <div class="flex items-baseline justify-between text-xs">
              <span class="font-bold tracking-wider text-white/55 uppercase">TINH BỘT</span>
              <span class="font-extrabold text-white tabular-nums">
                {{ carbActual }} / {{ carbTarget }}g
              </span>
            </div>
            <div class="mt-1.5 h-2 overflow-hidden rounded-full bg-white/8">
              <div
                class="h-full rounded-full bg-[#ffc233]"
                :style="{ width: barPercent(carbActual, carbTarget) }"
              />
            </div>
          </div>

          <div>
            <div class="flex items-baseline justify-between text-xs">
              <span class="font-bold tracking-wider text-white/55 uppercase">BÉO</span>
              <span class="font-extrabold text-white tabular-nums">
                {{ fatActual }} / {{ fatTarget }}g
              </span>
            </div>
            <div class="mt-1.5 h-2 overflow-hidden rounded-full bg-white/8">
              <div
                class="h-full rounded-full bg-[#2bc4ff]"
                :style="{ width: barPercent(fatActual, fatTarget) }"
              />
            </div>
          </div>
        </div>
      </div>

      <!-- Chế độ hội viên < 18 tuổi (BR-06) -->
      <div v-else-if="isUnder18" class="rounded-2xl border border-[#c8f135]/25 bg-[#c8f135]/8 p-4 text-xs leading-relaxed text-white/85">
        <strong class="text-[#c8f135]">Chế độ dinh dưỡng học đường (&lt; 18 tuổi):</strong> Không áp
        đặt con số Calo/Macro thâm hụt. Ưu tiên ăn đủ 4 nhóm chất và uống đủ nước theo hướng dẫn bên dưới.
      </div>

      <div v-else class="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-amber-400/25 bg-amber-400/8 p-4 text-xs leading-relaxed text-white/85">
        <div class="space-y-1">
          <p class="font-bold text-amber-200">Chưa thể tính mục tiêu Calo &amp; Macro cá nhân</p>
          <p class="text-white/70">
            {{
              summary?.promptMessageVi ||
              'Vui lòng cập nhật ngày sinh, giới tính, chiều cao và cân nặng để hệ thống tính chính xác theo công thức khoa học.'
            }}
          </p>
        </div>
        <RouterLink
          to="/member/account"
          class="inline-flex min-h-10 shrink-0 items-center rounded-full bg-[#c8f135] px-4 text-xs font-extrabold text-[#0b0e11]"
        >
          Cập nhật chỉ số
        </RouterLink>
      </div>

      <div class="mt-4 flex items-center justify-between gap-2 pt-1">
        <button
          type="button"
          class="min-h-10 cursor-pointer rounded-full bg-[#c8f135] px-4 py-2 text-xs font-extrabold text-[#0b0e11]"
          @click="menuSheetOpen = true"
        >
          {{ goalPillText }}
        </button>

        <button
          type="button"
          class="inline-flex min-h-10 cursor-pointer items-center gap-1 px-2 text-xs font-medium text-white/55 hover:text-white"
          @click="sourcesSheetOpen = true"
        >
          <Info class="h-3.5 w-3.5" />
          <span>Nguồn</span>
        </button>
      </div>
    </section>

    <!-- Bento 2 cột: Chụp bữa ăn + Nước (Image #5) -->
    <section class="grid grid-cols-2 items-stretch gap-3">
      <!-- Chụp bữa ăn (capture="environment" + nén ảnh trước tải lên) -->
      <button
        type="button"
        class="flex h-full min-h-46 cursor-pointer flex-col items-center justify-center gap-3 rounded-[1.8rem] border border-[#c8f135]/18 bg-gradient-to-b from-[#1a2214] to-[#14181e] p-4 text-center transition hover:border-[#c8f135]/50"
        @click="triggerMealCamera"
      >
        <div
          class="flex h-14 w-14 items-center justify-center rounded-2xl bg-[#c8f135]/14 text-[#c8f135]"
        >
          <Camera class="h-8 w-8" />
        </div>
        <span class="text-base font-extrabold text-[#c8f135]">Chụp bữa ăn</span>
      </button>

      <!-- Nước: chọn nhanh +250 / +500 và Hoàn tác ngay trong ô, không cần chuyển trang -->
      <div
        class="flex h-full min-h-46 flex-col items-center justify-between gap-2.5 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-3.5 text-center"
      >
        <button
          type="button"
          class="cursor-pointer"
          aria-label="Mở chi tiết lượng nước và nhắc uống"
          @click="waterSheetOpen = true"
        >
          <SegmentedRingGauge
            :value="waterConsumedMl"
            :max="waterTargetMl"
            :size="94"
            tone="cyan"
            :segments="36"
          >
            <span class="text-sm font-black text-white tabular-nums">
              {{ waterConsumedLiters }}
            </span>
            <span class="text-[10px] text-white/55 tabular-nums">/ {{ waterTargetLiters }} L</span>
          </SegmentedRingGauge>
        </button>

        <button
          type="button"
          class="cursor-pointer leading-tight"
          @click="waterSheetOpen = true"
        >
          <span class="block text-sm font-bold text-white">Nước</span>
          <span class="mt-0.5 block text-[11px] font-medium text-white/60 tabular-nums">
            {{ formatNumberVi(waterConsumedMl) }} / {{ formatNumberVi(waterTargetMl) }} ml
          </span>
        </button>

        <div class="w-full space-y-1.5">
          <div class="grid grid-cols-2 gap-1.5">
            <button
              type="button"
              class="min-h-10 cursor-pointer rounded-full border border-[#2bc4ff]/50 bg-[#2bc4ff]/14 px-2 py-1.5 text-xs font-extrabold text-white transition hover:bg-[#2bc4ff]/25 disabled:opacity-50"
              :disabled="waterBusy"
              @click="handleQuickWater(250)"
            >
              +250
            </button>
            <button
              type="button"
              class="min-h-10 cursor-pointer rounded-full border border-[#2bc4ff]/50 bg-[#2bc4ff]/14 px-2 py-1.5 text-xs font-extrabold text-white transition hover:bg-[#2bc4ff]/25 disabled:opacity-50"
              :disabled="waterBusy"
              @click="handleQuickWater(500)"
            >
              +500
            </button>
          </div>

          <button
            type="button"
            class="flex min-h-10 w-full cursor-pointer items-center justify-center gap-1.5 rounded-full border border-white/14 bg-white/[0.06] px-3 py-1.5 text-xs font-bold text-white/80 transition hover:border-white/30 hover:text-white disabled:cursor-not-allowed disabled:opacity-40"
            aria-label="Hoàn tác lần thêm nước gần nhất"
            :disabled="waterBusy || waterConsumedMl <= 0"
            @click="handleUndoWater"
          >
            <RotateCcw class="h-3.5 w-3.5" aria-hidden="true" />
            <span>Hoàn tác</span>
          </button>
        </div>
      </div>
    </section>

    <!-- Các bữa ăn (3 bữa chính + tối đa 3 bữa phụ) -->
    <section class="space-y-3">
      <div class="flex items-baseline justify-between">
        <h2 class="text-xl font-extrabold text-white">Các bữa ăn</h2>
        <span class="text-xs font-medium text-white/55 tabular-nums">{{ mealSlots.length }} bữa</span>
      </div>

      <div class="space-y-3">
        <div
          v-for="slot in mealSlots"
          :key="slot.mealType"
          role="button"
          tabindex="0"
          class="flex cursor-pointer items-center justify-between gap-3 rounded-[1.7rem] border border-white/8 bg-[#14181e] p-4 transition hover:border-[#c8f135]/35"
          @click="openMealDetail(slot)"
          @keydown.enter.prevent="openMealDetail(slot)"
          @keydown.space.prevent="openMealDetail(slot)"
        >
          <div class="flex min-w-0 items-center gap-3.5">
            <div
              class="flex h-14 w-14 shrink-0 items-center justify-center overflow-hidden rounded-full border border-white/10 bg-white/[0.05] text-2xl"
            >
              <img
                v-if="slot.imageUrl"
                :src="slot.imageUrl"
                :alt="slot.displayName"
                loading="lazy"
                decoding="async"
                class="h-full w-full object-cover"
                @error="markFoodImageBroken(slot.imageUrl)"
              />
              <span v-else aria-hidden="true">{{ slot.fallbackEmoji }}</span>
            </div>

            <div class="min-w-0">
              <div class="flex items-center gap-2">
                <span class="text-xs font-bold tracking-[0.12em] text-white/55 uppercase">
                  {{ slot.headerVi }}
                </span>
                <button
                  type="button"
                  class="flex h-6 w-6 cursor-pointer items-center justify-center rounded-full border transition"
                  :class="
                    slot.isEaten
                      ? 'border-[#c8f135] bg-[#c8f135]/18 text-[#c8f135]'
                      : 'border-white/30 text-transparent hover:border-white/60'
                  "
                  :aria-label="`Đánh dấu đã ăn bữa ${slot.headerVi}`"
                  :disabled="busyMealType === slot.mealType"
                  @click.stop="toggleMealCheck(slot)"
                >
                  <Check class="h-3.5 w-3.5" />
                </button>
              </div>
              <p class="mt-0.5 line-clamp-2 text-sm font-extrabold text-white">
                {{ slot.displayName }}
              </p>
              <p class="mt-0.5 truncate text-[11px] text-white/50">
                {{ slot.servingLabel }}
              </p>
            </div>
          </div>

          <div class="flex shrink-0 items-center gap-3 border-l border-white/8 pl-3">
            <span class="text-sm font-extrabold whitespace-nowrap text-white tabular-nums">
              {{ formatNumberVi(slot.displayKcal) }}
              <span class="text-xs font-normal text-white/55">kcal</span>
            </span>

            <button
              type="button"
              class="min-h-10 min-w-14 cursor-pointer rounded-full border border-white/16 bg-white/[0.05] px-3.5 text-xs font-bold text-white transition hover:border-[#c8f135]/50"
              @click.stop="openQuickSwap(slot)"
            >
              Đổi
            </button>
          </div>
        </div>

        <!-- Khung nét đứt thêm bữa phụ (quy tắc tối đa 3 bữa phụ: Phụ sáng, Phụ chiều, Phụ tối) -->
        <div
          v-if="availableSnackSlotsToAdd.length > 0"
          class="rounded-[1.7rem] border border-dashed border-[#c8f135]/40 bg-white/[0.02] px-4 py-5 text-center"
        >
          <p class="text-sm font-extrabold text-white">
            + Thêm bữa phụ (tối đa {{ MAX_SNACK_SLOTS }})
          </p>
          <div class="mt-3 flex flex-wrap items-center justify-center gap-2">
            <button
              v-for="snack in availableSnackSlotsToAdd"
              :key="snack.mealType"
              type="button"
              class="min-h-10 cursor-pointer rounded-full border border-white/14 bg-white/[0.05] px-4 py-1.5 text-xs font-bold text-white/85 transition hover:border-[#c8f135]/55 hover:bg-[#c8f135]/12 hover:text-white"
              @click="addSnackSlot(snack.mealType as SnackMealType)"
            >
              {{ snack.chipLabelVi }}
            </button>
          </div>
        </div>

        <p
          v-else
          class="rounded-2xl border border-white/8 bg-white/[0.02] px-4 py-2.5 text-center text-xs text-white/55"
        >
          Đã thêm đủ {{ MAX_SNACK_SLOTS }}/{{ MAX_SNACK_SLOTS }} bữa phụ hôm nay · Chạm vào bữa phụ bất kỳ để tuỳ chỉnh hoặc xoá bớt.
        </p>

        <p class="pt-1 text-center text-[11px] text-white/45">
          Số liệu dinh dưỡng chỉ là ước tính, không thay thế tư vấn y tế.
        </p>
      </div>
    </section>

    <!-- Bảng trượt NƯỚC HÔM NAY (Hiển thị chính xác tuyệt đối đến từng ml / 0,001 L — không làm tròn) -->
    <MemberBottomSheet :open="waterSheetOpen" @close="waterSheetOpen = false">
      <div class="pb-2">
        <div
          class="flex items-start gap-4 rounded-[1.7rem] border border-white/10 bg-[#1e242d] p-4"
        >
          <SegmentedRingGauge
            :value="waterConsumedMl"
            :max="waterTargetMl"
            :size="112"
            tone="cyan"
            :segments="40"
          >
            <span class="text-lg font-black text-white tabular-nums">{{
              waterConsumedLiters
            }}</span>
            <span class="text-xs text-white/60 tabular-nums">/ {{ waterTargetLiters }} L</span>
          </SegmentedRingGauge>

          <div class="min-w-0 flex-1">
            <p class="text-xs font-bold tracking-[0.14em] text-white/60 uppercase">NƯỚC HÔM NAY</p>
            <p class="mt-1 text-xs font-semibold text-[#2bc4ff] tabular-nums">
              Đã uống {{ formatNumberVi(waterConsumedMl) }} / {{ formatNumberVi(waterTargetMl) }} ml
            </p>
            <p class="mt-0.5 text-sm text-white/80 tabular-nums">
              Còn {{ formatNumberVi(waterRemainingMl) }} ml ({{ waterRemainingLiters }} L) ·
              <button
                type="button"
                class="cursor-pointer font-bold text-[#c8f135] hover:underline"
                @click="openReminderSheet"
              >
                Nhắc uống ›
              </button>
            </p>

            <div class="mt-3 flex flex-wrap items-center gap-2">
              <button
                type="button"
                class="min-h-11 cursor-pointer rounded-full border border-[#2bc4ff]/55 bg-[#2bc4ff]/14 px-4 text-xs font-extrabold text-white transition hover:bg-[#2bc4ff]/25"
                :disabled="waterBusy"
                @click="handleQuickWater(250)"
              >
                +250 ml
              </button>
              <button
                type="button"
                class="min-h-11 cursor-pointer rounded-full border border-[#2bc4ff]/55 bg-[#2bc4ff]/14 px-4 text-xs font-extrabold text-white transition hover:bg-[#2bc4ff]/25"
                :disabled="waterBusy"
                @click="handleQuickWater(500)"
              >
                +500 ml
              </button>
              <button
                type="button"
                class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/14 bg-white/[0.06] text-white/75 transition hover:text-white"
                aria-label="Hoàn tác lần thêm nước gần nhất"
                title="Hoàn tác"
                :disabled="waterBusy"
                @click="handleUndoWater"
              >
                <RotateCcw class="h-4 w-4" />
              </button>
            </div>

            <!-- Nhập lượng nước chính xác đến từng ml (cỡ chữ 16px chuẩn iOS) -->
            <form
              class="mt-2.5 flex items-center gap-2"
              @submit.prevent="handleCustomWaterSubmit"
            >
              <input
                v-model="customWaterMlInput"
                type="number"
                inputmode="numeric"
                min="10"
                max="2000"
                step="1"
                aria-label="Nhập số ml nước chính xác"
                placeholder="Số ml lẻ"
                class="min-h-11 w-28 rounded-full border border-white/14 bg-[#11151c] px-3.5 text-center text-base font-bold text-white tabular-nums placeholder:text-white/40"
              />
              <button
                type="submit"
                class="min-h-11 cursor-pointer rounded-full border border-white/16 bg-white/[0.08] px-3.5 text-xs font-extrabold text-white transition hover:border-[#2bc4ff]/60 hover:bg-[#2bc4ff]/18"
                :disabled="waterBusy"
              >
                + Thêm ml
              </button>
            </form>

            <button
              type="button"
              class="mt-2.5 inline-flex min-h-8 cursor-pointer items-center gap-1 text-xs text-white/55 hover:text-white"
              @click="
                waterSheetOpen = false;
                sourcesSheetOpen = true
              "
            >
              <Info class="h-3.5 w-3.5" />
              <span>Nguồn</span>
            </button>
          </div>
        </div>
      </div>
    </MemberBottomSheet>

    <!-- Bảng trượt NHẮC UỐNG WEB PUSH TỪ SERVER (Đủ 4 trạng thái: chưa cài app, chưa cấp quyền, đã từ chối, đã bật) -->
    <MemberBottomSheet
      :open="reminderSheetOpen"
      title="Nhắc uống nước (Web Push)"
      subtitle="Thông báo đẩy gửi từ máy chủ — chỉ kích hoạt khi bạn chủ động bấm bật"
      @close="reminderSheetOpen = false"
    >
      <div class="space-y-4 pb-2">
        <!-- Trạng thái 1: Chưa cài đặt ứng dụng lên Màn hình chính -->
        <div
          v-if="pushUiState === 'not-installed'"
          class="rounded-2xl border border-amber-400/35 bg-amber-400/12 p-4"
        >
          <div class="flex items-start gap-3">
            <Smartphone class="mt-0.5 h-5 w-5 shrink-0 text-amber-300" />
            <div class="space-y-2 text-xs leading-relaxed text-white/85">
              <p class="text-sm font-bold text-amber-200">Trạng thái: Chưa cài ứng dụng</p>
              <p>
                Bạn đang mở trên trình duyệt. Hãy thêm Smart Fitness vào
                <strong>Màn hình chính</strong> để nhận thông báo đẩy Web Push ổn định trên cả
                iPhone và Android.
              </p>
              <div class="flex flex-wrap gap-2 pt-1">
                <button
                  type="button"
                  class="min-h-11 cursor-pointer rounded-full bg-[#c8f135] px-4 text-xs font-extrabold text-[#0b0e11]"
                  @click="
                    reminderSheetOpen = false;
                    requestContextualInstallPrompt('reminder-enabled')
                  "
                >
                  Hướng dẫn cài lên Màn hình chính
                </button>
                <button
                  v-if="!pushCapability.iosRequiresStandalone"
                  type="button"
                  class="min-h-11 cursor-pointer rounded-full border border-white/15 bg-white/8 px-4 text-xs font-bold text-white"
                  :disabled="reminderBusy"
                  @click="handleEnableWaterReminderPush"
                >
                  Vẫn bật trên trình duyệt này
                </button>
              </div>
            </div>
          </div>
        </div>

        <!-- Trạng thái 2: Đã từ chối quyền thông báo -->
        <div
          v-else-if="pushUiState === 'permission-denied'"
          class="rounded-2xl border border-red-400/35 bg-red-500/12 p-4"
        >
          <div class="flex items-start gap-3">
            <ShieldAlert class="mt-0.5 h-5 w-5 shrink-0 text-red-300" />
            <div class="space-y-1.5 text-xs leading-relaxed text-white/85">
              <p class="text-sm font-bold text-red-200">Trạng thái: Đã từ chối quyền thông báo</p>
              <p>
                Trình duyệt không cho phép ứng dụng hỏi lại tự động. Để bật lại: vào
                <strong>Cài đặt điện thoại / Trình duyệt → Thông báo → Smart Fitness → Cho phép</strong>,
                sau đó mở lại bảng này.
              </p>
            </div>
          </div>
        </div>

        <!-- Trạng thái 3: Chưa cấp quyền (chờ người dùng bấm Bật) -->
        <div
          v-else-if="pushUiState === 'permission-default'"
          class="rounded-2xl border border-[#2bc4ff]/35 bg-[#2bc4ff]/10 p-4"
        >
          <p class="text-sm font-bold text-white">Trạng thái: Chưa cấp quyền thông báo</p>
          <p class="mt-1 text-xs leading-relaxed text-white/75">
            Ứng dụng tôn trọng quyền riêng tư và chỉ xin quyền thông báo khi bạn bấm nút bên dưới.
          </p>
          <button
            type="button"
            class="mt-3 flex min-h-12 w-full cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] px-5 text-sm font-extrabold text-[#0b0e11]"
            :disabled="reminderBusy"
            @click="handleEnableWaterReminderPush"
          >
            <Bell class="h-4 w-4" />
            <span>{{ reminderBusy ? 'Đang kích hoạt...' : 'Cấp quyền & Bật Nhắc uống' }}</span>
          </button>
        </div>

        <!-- Trạng thái 4: Đã cấp quyền / Cấu hình chu kỳ nhắc từ Server -->
        <div v-else class="space-y-3 rounded-2xl border border-[#c8f135]/30 bg-white/[0.04] p-4">
          <div class="flex items-center justify-between">
            <span class="text-sm font-bold text-[#c8f135]">
              {{
                water?.reminder.enabled
                  ? 'Đang bật Nhắc uống từ máy chủ (08:00–21:00)'
                  : 'Đã cấp quyền · Nhắc uống đang tắt'
              }}
            </span>
          </div>

          <label class="block">
            <span class="mb-1 block text-xs text-white/60">Chu kỳ nhắc uống</span>
            <select
              v-model.number="reminderInterval"
              class="min-h-12 w-full rounded-2xl border border-white/12 bg-[#11151c] px-3.5 text-base font-semibold text-white"
            >
              <option :value="60">Mỗi 60 phút</option>
              <option :value="90">Mỗi 90 phút (Khuyên dùng)</option>
              <option :value="120">Mỗi 120 phút</option>
            </select>
          </label>

          <div class="flex flex-wrap gap-2 pt-1">
            <button
              type="button"
              class="flex min-h-12 flex-1 cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] px-4 text-xs font-extrabold text-[#0b0e11]"
              :disabled="reminderBusy"
              @click="handleEnableWaterReminderPush"
            >
              <Bell class="h-4 w-4" />
              <span>{{ water?.reminder.enabled ? 'Lưu chu kỳ' : 'Bật Nhắc uống' }}</span>
            </button>

            <button
              type="button"
              class="min-h-12 cursor-pointer rounded-full border border-white/15 bg-white/8 px-4 text-xs font-bold text-white"
              :disabled="reminderBusy"
              @click="handleTestServerWaterPush"
            >
              Gửi thử từ Server
            </button>

            <button
              v-if="water?.reminder.enabled"
              type="button"
              class="inline-flex min-h-12 cursor-pointer items-center gap-1 rounded-full border border-red-400/35 bg-red-500/12 px-4 text-xs font-bold text-red-300"
              :disabled="reminderBusy"
              @click="handleDisableWaterReminder"
            >
              <BellOff class="h-3.5 w-3.5" />
              <span>Tắt</span>
            </button>
          </div>
        </div>

        <p v-if="reminderStatusNote" class="text-xs font-semibold text-[#c8f135]">
          {{ reminderStatusNote }}
        </p>
      </div>
    </MemberBottomSheet>

    <!-- Bảng trượt Chụp bữa ăn & Nén ảnh trước khi tải lên -->
    <MemberBottomSheet
      :open="mealPhotoSheetOpen"
      title="Ảnh bữa ăn (Đã nén thông minh)"
      subtitle="Ảnh từ camera sau được nén trực tiếp trên máy trước khi tải lên"
      @close="mealPhotoSheetOpen = false"
    >
      <div class="space-y-4 pb-2">
        <div
          v-if="compressingPhoto"
          class="flex items-center justify-center gap-2 py-8 text-sm text-white/70"
        >
          <Loader2 class="h-5 w-5 animate-spin text-[#c8f135]" />
          <span>Đang nén ảnh bữa ăn...</span>
        </div>

        <template v-else-if="compressedPhoto">
          <img
            :src="compressedPhoto.previewDataUrl"
            alt="Xem trước ảnh bữa ăn đã nén"
            class="max-h-56 w-full rounded-2xl object-cover"
          />

          <div
            class="flex items-center justify-between rounded-2xl border border-[#c8f135]/30 bg-[#c8f135]/10 px-4 py-2.5 text-xs"
          >
            <span class="text-white/75">
              Gốc: <strong>{{ formatKb(compressedPhoto.originalBytes) }}</strong> → Sau nén:
              <strong class="text-[#c8f135]">{{ formatKb(compressedPhoto.compressedBytes) }}</strong>
            </span>
            <span class="font-bold text-[#c8f135]">
              {{ compressedPhoto.width }}×{{ compressedPhoto.height }}px
            </span>
          </div>

          <div class="grid grid-cols-2 gap-2.5">
            <label class="block">
              <span class="mb-1 block text-xs text-white/60">Bữa ăn</span>
              <select
                v-model="photoMealType"
                class="min-h-12 w-full rounded-2xl border border-white/12 bg-[#11151c] px-3 text-base font-semibold text-white"
              >
                <option value="Breakfast">Bữa sáng</option>
                <option value="MorningSnack">Phụ sáng</option>
                <option value="Lunch">Bữa trưa</option>
                <option value="Snack">Phụ chiều</option>
                <option value="Dinner">Bữa tối</option>
                <option value="EveningSnack">Phụ tối</option>
              </select>
            </label>

            <label class="block">
              <span class="mb-1 block text-xs text-white/60">Gắn món ăn</span>
              <select
                v-model="photoSelectedFoodId"
                class="min-h-12 w-full rounded-2xl border border-white/12 bg-[#11151c] px-3 text-base font-semibold text-white"
              >
                <option value="">Chỉ lưu ảnh</option>
                <option
                  v-for="f in foods.filter((x) => !isSnackMealType(photoMealType) || x.isSnackAllowed)"
                  :key="f.id"
                  :value="f.id"
                >
                  {{ f.name }} ({{ Math.round(f.calories) }} kcal)
                </option>
              </select>
            </label>
          </div>

          <button
            type="button"
            class="flex min-h-13 w-full cursor-pointer items-center justify-center rounded-full bg-[#c8f135] text-base font-extrabold text-[#0b0e11]"
            :disabled="uploadingPhoto"
            @click="submitCompressedMealPhoto"
          >
            {{ uploadingPhoto ? 'Đang tải ảnh lên...' : 'Lưu ảnh bữa ăn & Ghi nhật ký' }}
          </button>
        </template>
      </div>
    </MemberBottomSheet>

    <!-- Bảng trượt CHI TIẾT BỮA ĂN (tổng Calo, thanh Macro 3 màu, tăng/giảm khẩu phần, Đổi món, Xoá, + Thêm món vào bữa) -->
    <MemberBottomSheet :open="activeDetailMeal !== null" @close="closeMealDetail">
      <div v-if="activeDetailMeal" class="space-y-4 pb-2">
        <!-- Chế độ 1: Tổng quan bữa ăn -->
        <template v-if="detailPickerMode === null">
          <!-- Header: Tên bữa + Tổng kcal + Nút Đã ăn -->
          <div class="flex items-start justify-between gap-3 pt-1">
            <div>
              <p class="text-xs font-bold tracking-[0.14em] text-white/55 uppercase">
                {{ activeDetailMeal.sheetHeaderVi }}
              </p>
              <p class="mt-0.5 text-3xl font-black tracking-tight text-white tabular-nums">
                {{ formatNumberVi(activeDetailMeal.displayKcal) }} kcal
              </p>
            </div>

            <button
              type="button"
              class="flex cursor-pointer flex-col items-center gap-1 disabled:opacity-50"
              :disabled="busyMealType === activeDetailMeal.mealType"
              :aria-label="`Đánh dấu đã ăn ${activeDetailMeal.sheetHeaderVi}`"
              @click="toggleMealCheck(activeDetailMeal)"
            >
              <span
                class="flex h-9 w-9 items-center justify-center rounded-full border-2 transition"
                :class="
                  activeDetailMeal.isEaten
                    ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                    : 'border-white/50 text-transparent hover:border-[#c8f135]'
                "
              >
                <Check class="h-4.5 w-4.5 stroke-[2.75]" />
              </span>
              <span
                class="text-xs font-bold"
                :class="activeDetailMeal.isEaten ? 'text-[#c8f135]' : 'text-white/70'"
              >
                Đã ăn
              </span>
            </button>
          </div>

          <!-- Thanh phân bổ Macro 3 màu + tóm tắt Đạm · Tinh bột · Béo -->
          <div class="space-y-2">
            <div class="flex h-2 w-full overflow-hidden rounded-full bg-white/10">
              <div
                class="h-full bg-[#ff4d7d] transition-all duration-300"
                :style="{ width: detailMacroBarWidths.protein }"
              />
              <div
                class="h-full bg-[#f5b942] transition-all duration-300"
                :style="{ width: detailMacroBarWidths.carb }"
              />
              <div
                class="h-full bg-[#2bc4ff] transition-all duration-300"
                :style="{ width: detailMacroBarWidths.fat }"
              />
            </div>
            <p class="text-sm font-medium text-white/75 tabular-nums">
              Đạm {{ activeDetailMeal.totalProteinG }}g · Tinh bột
              {{ activeDetailMeal.totalCarbG }}g · Béo {{ activeDetailMeal.totalFatG }}g
            </p>
          </div>

          <!-- Danh sách món ăn trong bữa -->
          <div v-if="activeDetailMeal.items.length > 0" class="max-h-72 space-y-3 overflow-y-auto pr-0.5">
            <div
              v-for="item in activeDetailMeal.items"
              :key="item.key"
              class="overflow-hidden rounded-[1.35rem] border border-white/10 bg-white/[0.04]"
            >
              <div class="flex items-center justify-between gap-3 p-3.5">
                <div class="flex min-w-0 items-center gap-3">
                  <div
                    class="flex h-13 w-13 shrink-0 items-center justify-center overflow-hidden rounded-full border border-white/10 bg-white/[0.05] text-xl"
                  >
                    <img
                      v-if="item.imageUrl"
                      :src="item.imageUrl"
                      :alt="item.foodName"
                      loading="lazy"
                      decoding="async"
                      class="h-full w-full object-cover"
                      @error="markFoodImageBroken(item.imageUrl)"
                    />
                    <span v-else aria-hidden="true">{{ activeDetailMeal.fallbackEmoji }}</span>
                  </div>

                  <div class="min-w-0">
                    <p class="truncate text-sm font-extrabold text-white">
                      {{ item.foodName }}
                    </p>
                    <p class="mt-0.5 truncate text-xs font-bold text-[#c8f135] tabular-nums">
                      {{ formatServingsVi(item.servings) }} phần · {{ item.servingUnit }}
                    </p>
                    <p class="mt-1 flex flex-wrap items-center gap-x-2 gap-y-0.5 text-xs text-white/75 tabular-nums">
                      <span class="font-extrabold text-white">
                        {{ formatNumberVi(Math.round(item.kcal)) }} kcal
                      </span>
                      <span class="inline-flex items-center gap-1">
                        <span class="h-1.5 w-1.5 rounded-full bg-[#ff4d7d]" aria-hidden="true" />
                        Đ {{ Math.round(item.proteinG) }}
                      </span>
                      <span class="inline-flex items-center gap-1">
                        <span class="h-1.5 w-1.5 rounded-full bg-[#f5b942]" aria-hidden="true" />
                        C {{ Math.round(item.carbG) }}
                      </span>
                      <span class="inline-flex items-center gap-1">
                        <span class="h-1.5 w-1.5 rounded-full bg-[#2bc4ff]" aria-hidden="true" />
                        B {{ Math.round(item.fatG) }}
                      </span>
                    </p>
                  </div>
                </div>

                <!-- Stepper khẩu phần − 0,25 + -->
                <div class="flex shrink-0 items-center gap-2">
                  <button
                    type="button"
                    class="flex h-8 w-8 cursor-pointer items-center justify-center rounded-full border border-white/14 bg-white/[0.06] text-white transition hover:border-[#c8f135]/50 disabled:opacity-40"
                    aria-label="Giảm khẩu phần"
                    :disabled="busyMealType === activeDetailMeal.mealType || item.servings <= 0.25"
                    @click="adjustItemServings(activeDetailMeal, item, -0.25)"
                  >
                    <Minus class="h-3.5 w-3.5" />
                  </button>
                  <span class="min-w-8 text-center text-sm font-extrabold text-white tabular-nums">
                    {{ formatServingsVi(item.servings) }}
                  </span>
                  <button
                    type="button"
                    class="flex h-8 w-8 cursor-pointer items-center justify-center rounded-full border border-white/14 bg-white/[0.06] text-white transition hover:border-[#c8f135]/50 disabled:opacity-40"
                    aria-label="Tăng khẩu phần"
                    :disabled="busyMealType === activeDetailMeal.mealType || item.servings >= 10"
                    @click="adjustItemServings(activeDetailMeal, item, 0.25)"
                  >
                    <Plus class="h-3.5 w-3.5" />
                  </button>
                </div>
              </div>

              <!-- Thanh nút Đổi món | Xoá -->
              <div class="grid grid-cols-2 divide-x divide-white/8 border-t border-white/8">
                <button
                  type="button"
                  class="flex min-h-11 cursor-pointer items-center justify-center gap-1.5 text-xs font-bold text-white/85 transition hover:bg-white/[0.04] hover:text-white disabled:opacity-50"
                  :disabled="busyMealType === activeDetailMeal.mealType"
                  @click="openDetailReplaceFood(item)"
                >
                  <ArrowLeftRight class="h-3.5 w-3.5" />
                  <span>Đổi món</span>
                </button>
                <button
                  type="button"
                  class="flex min-h-11 cursor-pointer items-center justify-center gap-1.5 text-xs font-bold text-white/75 transition hover:bg-rose-500/12 hover:text-rose-300 disabled:opacity-50"
                  :disabled="busyMealType === activeDetailMeal.mealType"
                  @click="removeMealItem(activeDetailMeal, item)"
                >
                  <Trash2 class="h-3.5 w-3.5" />
                  <span>Xoá</span>
                </button>
              </div>
            </div>
          </div>

          <div
            v-else
            class="rounded-2xl border border-dashed border-white/15 bg-white/[0.02] px-4 py-6 text-center text-xs text-white/60"
          >
            Bữa này hiện chưa có món nào. Bấm nút bên dưới để thêm món từ danh sách.
          </div>

          <!-- Nút + Thêm món vào bữa ăn -->
          <button
            type="button"
            class="flex min-h-12 w-full cursor-pointer items-center justify-center gap-2 rounded-2xl border border-white/16 bg-transparent px-4 text-sm font-bold text-white transition hover:border-[#c8f135]/55 hover:bg-white/[0.03]"
            :disabled="busyMealType === activeDetailMeal.mealType"
            @click="openDetailAddFood"
          >
            <Plus class="h-4 w-4" />
            <span>Thêm món vào bữa ăn</span>
          </button>

          <!-- Nút Xóa bữa ăn (dành cho các bữa phụ) -->
          <button
            v-if="activeDetailMeal.isSnack"
            type="button"
            class="flex min-h-12 w-full cursor-pointer items-center justify-center gap-2 rounded-2xl border border-rose-400/30 bg-rose-500/10 px-4 text-sm font-bold text-rose-300 transition hover:border-rose-400/55 hover:bg-rose-500/18 disabled:opacity-50"
            :disabled="busyMealType === activeDetailMeal.mealType"
            @click="removeSnackSlot(activeDetailMeal)"
          >
            <Trash2 class="h-4 w-4" />
            <span>Xóa bữa ăn</span>
          </button>

          <!-- Nút chính Xong -->
          <button
            type="button"
            class="flex min-h-13 w-full cursor-pointer items-center justify-center rounded-full bg-[#c8f135] text-base font-extrabold text-[#0b0e11] transition hover:brightness-105"
            @click="closeMealDetail"
          >
            Xong
          </button>
        </template>

        <!-- Chế độ 2: Chọn món để Thêm vào bữa hoặc Đổi món (nội tuyến trong cùng bottom sheet) -->
        <template v-else>
          <div class="flex items-center gap-2.5 pt-1">
            <button
              type="button"
              class="flex h-9 w-9 shrink-0 cursor-pointer items-center justify-center rounded-full border border-white/12 bg-white/[0.05] text-white transition hover:border-[#c8f135]/50"
              aria-label="Quay lại chi tiết bữa ăn"
              @click="detailPickerMode = null"
            >
              <ArrowLeft class="h-4 w-4" />
            </button>
            <div class="min-w-0">
              <p class="truncate text-base font-extrabold text-white">
                {{
                  detailPickerMode.type === 'add'
                    ? `Thêm món vào ${activeDetailMeal.chipLabelVi}`
                    : `Đổi món · ${activeDetailMeal.chipLabelVi}`
                }}
              </p>
              <p class="truncate text-xs text-white/55">
                {{
                  activeDetailMeal.isSnack
                    ? 'Danh sách món phụ lành mạnh tính sẵn Calo, Đạm, Carb, Béo'
                    : 'Chọn món từ danh mục món Việt & Eat Clean tính sẵn Calo, Macro'
                }}
              </p>
            </div>
          </div>

          <div class="grid grid-cols-3 gap-2">
            <input
              v-model="detailPickerSearch"
              type="search"
              placeholder="Tìm cá hồi, ức gà, salad, phở..."
              class="col-span-2 min-h-12 rounded-2xl border border-white/12 bg-[#11151c] px-3.5 text-base text-white placeholder:text-white/40"
            />
            <input
              v-model="detailPickerServings"
              type="number"
              step="0.25"
              min="0.25"
              max="10"
              aria-label="Số khẩu phần"
              placeholder="Khẩu phần"
              class="min-h-12 rounded-2xl border border-white/12 bg-[#11151c] px-3 text-center text-base font-bold text-white"
            />
          </div>

          <div class="max-h-80 space-y-2 overflow-y-auto pr-0.5">
            <button
              v-for="food in filteredDetailPickerFoods"
              :key="food.id"
              type="button"
              class="flex min-h-16 w-full cursor-pointer items-center justify-between gap-3 rounded-2xl border border-white/10 bg-white/[0.04] px-3 py-2.5 text-left transition hover:border-[#c8f135]/50 disabled:opacity-50"
              :disabled="busyMealType === activeDetailMeal.mealType"
              @click="pickFoodInDetailSheet(food)"
            >
              <div class="flex min-w-0 items-center gap-3">
                <div
                  class="flex h-12 w-12 shrink-0 items-center justify-center overflow-hidden rounded-full border border-white/10 bg-white/[0.05] text-lg"
                >
                  <img
                    v-if="getFoodPhoto(food.code, food.imageUrl)"
                    :src="getFoodPhoto(food.code, food.imageUrl)!"
                    :alt="food.name"
                    loading="lazy"
                    decoding="async"
                    class="h-full w-full object-cover"
                    @error="markFoodImageBroken(getFoodPhoto(food.code, food.imageUrl))"
                  />
                  <span v-else aria-hidden="true">🍲</span>
                </div>
                <div class="min-w-0">
                  <p class="truncate text-sm font-bold text-white">{{ food.name }}</p>
                  <p class="truncate text-xs text-white/55">
                    {{ food.servingUnit }} · Đạm
                    {{ roundMacro(food.proteinG * Math.min(10, Math.max(0.25, Number.parseFloat(detailPickerServings) || 1))) }}g
                    · Carb
                    {{ roundMacro(food.carbG * Math.min(10, Math.max(0.25, Number.parseFloat(detailPickerServings) || 1))) }}g
                    · Béo
                    {{ roundMacro(food.fatG * Math.min(10, Math.max(0.25, Number.parseFloat(detailPickerServings) || 1))) }}g
                  </p>
                </div>
              </div>
              <span class="shrink-0 text-xs font-extrabold text-[#c8f135] tabular-nums">
                {{ formatNumberVi(Math.round(food.calories * Math.min(10, Math.max(0.25, Number.parseFloat(detailPickerServings) || 1)))) }} kcal
              </span>
            </button>

            <p
              v-if="filteredDetailPickerFoods.length === 0"
              class="py-6 text-center text-xs text-white/55"
            >
              Không tìm thấy món ăn phù hợp với từ khoá.
            </p>
          </div>
        </template>
      </div>
    </MemberBottomSheet>

    <!-- Bảng trượt Đổi món ăn nhanh từ nút Đổi ngoài thẻ bữa ăn -->
    <MemberBottomSheet
      :open="swapMealSlot !== null"
      title="Đổi món ăn"
      subtitle="Danh mục món Việt & Eat Clean tính sẵn Calo, Đạm, Tinh bột, Béo"
      @close="swapMealSlot = null"
    >
      <div class="space-y-3 pb-2">
        <div class="grid grid-cols-3 gap-2">
          <input
            v-model="foodSearchQuery"
            type="search"
            placeholder="Tìm cá hồi, ức gà, salad, phở bò..."
            class="col-span-2 min-h-12 rounded-2xl border border-white/12 bg-[#11151c] px-3.5 text-base text-white placeholder:text-white/40"
          />
          <input
            v-model="swapServings"
            type="number"
            step="0.25"
            min="0.25"
            max="10"
            placeholder="Khẩu phần"
            class="min-h-12 rounded-2xl border border-white/12 bg-[#11151c] px-3 text-center text-base font-bold text-white"
          />
        </div>

        <div class="max-h-80 space-y-2 overflow-y-auto">
          <button
            v-for="food in filteredSwapFoods"
            :key="food.id"
            type="button"
            class="flex min-h-16 w-full cursor-pointer items-center justify-between gap-3 rounded-2xl border border-white/10 bg-white/[0.04] px-3 py-2.5 text-left transition hover:border-[#c8f135]/50"
            @click="selectFoodForSlot(food)"
          >
            <div class="flex min-w-0 items-center gap-3">
              <div
                class="flex h-13 w-13 shrink-0 items-center justify-center overflow-hidden rounded-xl border border-white/10 bg-white/[0.05] text-lg"
              >
                <img
                  v-if="getFoodPhoto(food.code, food.imageUrl)"
                  :src="getFoodPhoto(food.code, food.imageUrl)!"
                  :alt="food.name"
                  loading="lazy"
                  decoding="async"
                  class="h-full w-full object-cover"
                  @error="markFoodImageBroken(getFoodPhoto(food.code, food.imageUrl))"
                />
                <span v-else aria-hidden="true">🍲</span>
              </div>
              <div class="min-w-0">
                <p class="truncate text-sm font-bold text-white">{{ food.name }}</p>
                <p class="truncate text-xs text-white/55">
                  {{ food.servingUnit }} · Đạm
                  {{ roundMacro(food.proteinG * Math.min(10, Math.max(0.25, Number.parseFloat(swapServings) || 1))) }}g
                  · Carb
                  {{ roundMacro(food.carbG * Math.min(10, Math.max(0.25, Number.parseFloat(swapServings) || 1))) }}g
                  · Béo
                  {{ roundMacro(food.fatG * Math.min(10, Math.max(0.25, Number.parseFloat(swapServings) || 1))) }}g
                </p>
              </div>
            </div>
            <span class="shrink-0 text-xs font-extrabold text-[#c8f135] tabular-nums">
              {{ formatNumberVi(Math.round(food.calories * Math.min(10, Math.max(0.25, Number.parseFloat(swapServings) || 1)))) }} kcal
            </span>
          </button>
        </div>
      </div>
    </MemberBottomSheet>

    <!-- Bảng trượt Menu Tùy chọn Thực đơn & AI -->
    <MemberBottomSheet
      :open="menuSheetOpen"
      title="Chế độ ngày & Trợ lý AI"
      subtitle="Điều chỉnh Ngày tập / Ngày nghỉ hoặc hỏi Trợ lý Dinh dưỡng AI"
      @close="menuSheetOpen = false"
    >
      <div class="space-y-2.5 pb-2">
        <div class="grid grid-cols-2 gap-2">
          <button
            type="button"
            class="min-h-12 cursor-pointer rounded-2xl border border-[#c8f135]/40 bg-[#c8f135]/14 px-3 text-xs font-bold text-[#c8f135]"
            @click="toggleTrainingDay(true)"
          >
            Hôm nay: Ngày có tập
          </button>
          <button
            type="button"
            class="min-h-12 cursor-pointer rounded-2xl border border-white/12 bg-white/[0.04] px-3 text-xs font-bold text-white"
            @click="toggleTrainingDay(false)"
          >
            Hôm nay: Ngày nghỉ
          </button>
        </div>

        <RouterLink
          to="/member/ai-nutrition"
          class="flex min-h-14 items-center justify-between rounded-2xl border border-white/10 bg-white/[0.04] px-4 text-sm font-bold text-white hover:border-[#c8f135]/40"
          @click="menuSheetOpen = false"
        >
          <span>Mở Trợ lý Hỏi đáp RAG & Lộ trình AI</span>
          <ChevronRight class="h-5 w-5 text-white/45" />
        </RouterLink>
      </div>
    </MemberBottomSheet>

    <!-- Bảng trượt Nguồn khoa học (TBD-06) -->
    <MemberBottomSheet
      :open="sourcesSheetOpen"
      title="Nguồn định mức Calo & Nước"
      subtitle="Tổng hợp từ 9 nguồn tài liệu khoa học quốc tế (TBD-06)"
      @close="sourcesSheetOpen = false"
    >
      <div class="space-y-2.5 pb-2 text-xs text-white/80">
        <div class="rounded-2xl border border-white/10 bg-white/[0.04] p-3.5">
          <p class="font-bold text-[#2bc4ff]">Định mức nước uống</p>
          <p class="mt-1 leading-relaxed text-white/65">
            {{
              water?.sourceNoteVi ??
              '35 ml/kg cân nặng cơ bản (EFSA 2010 / ACSM 2007) cộng thêm 500 ml trong ngày tập luyện.'
            }}
          </p>
        </div>
        <div
          v-for="src in summary?.target?.sources ?? []"
          :key="src.code"
          class="rounded-2xl border border-white/10 bg-white/[0.04] p-3.5"
        >
          <p class="font-bold text-[#c8f135]">{{ src.order }}. {{ src.title }}</p>
          <p class="mt-1 leading-relaxed text-white/65">{{ src.reference }}</p>
        </div>
      </div>
    </MemberBottomSheet>
  </div>
</template>
