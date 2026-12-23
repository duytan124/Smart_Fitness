import { openDB, type DBSchema, type IDBPDatabase } from 'idb'
import { readonly, ref } from 'vue'

export const OFFLINE_DB_NAME = 'smart_fitness_offline' as const
export const OFFLINE_DB_VERSION = 2
export const WORKOUT_SETS_QUEUE_STORE = 'workout_sets_queue' as const
export const WEEKLY_WORKOUT_CACHE_STORE = 'weekly_workout_cache' as const

/**
 * Bản ghi hiệp tập/mức tạ lưu tạm ngoại tuyến.
 * QUAN TRỌNG: IndexedDB CHỈ dùng cho nhật ký hiệp tập/mức tạ và bộ đệm giáo án tuần.
 * KHÔNG phụ thuộc Background Sync API — đồng bộ ngay khi mở app hoặc khi có mạng trở lại.
 */
export interface OfflineWorkoutSetRecord {
  clientUuid: string
  workoutSessionId: string
  exerciseId: string
  exerciseName?: string
  substitutedFromExerciseId?: string
  substitutedFromExerciseName?: string
  setNumber: number
  reps: number
  weightKg: number
  rpe?: number
  note?: string
  recordedAtIso: string
  synced: 0 | 1
}

export interface WeeklyWorkoutCacheEntry {
  cacheKey: string
  updatedAtIso: string
  payloadJson: string
}

interface SmartFitnessOfflineSchema extends DBSchema {
  workout_sets_queue: {
    key: string
    value: OfflineWorkoutSetRecord
    indexes: {
      'by-created-at': string
      'by-synced': 0 | 1
    }
  }
  weekly_workout_cache: {
    key: string
    value: WeeklyWorkoutCacheEntry
  }
}

let dbPromise: Promise<IDBPDatabase<SmartFitnessOfflineSchema>> | null = null
let storagePersistRequested = false

const pendingSetsCountState = ref<number>(0)
const storagePersistedState = ref<boolean>(false)

export const pendingSetsCount = readonly(pendingSetsCountState)
export const storagePersisted = readonly(storagePersistedState)

export function isOfflineDbSupported(): boolean {
  return typeof indexedDB !== 'undefined'
}

/**
 * Yêu cầu trình duyệt giữ bền vững bộ nhớ IndexedDB (navigator.storage.persist) để iOS/Android không tự xóa.
 */
export async function ensurePersistentStorage(): Promise<boolean> {
  if (typeof navigator === 'undefined' || !navigator.storage) {
    return false
  }
  try {
    if (typeof navigator.storage.persisted === 'function') {
      const already = await navigator.storage.persisted()
      if (already) {
        storagePersistedState.value = true
        return true
      }
    }
    if (!storagePersistRequested && typeof navigator.storage.persist === 'function') {
      storagePersistRequested = true
      const granted = await navigator.storage.persist()
      storagePersistedState.value = granted
      return granted
    }
  } catch {
    // Bỏ qua nếu trình duyệt hạn chế quyền trong tab ẩn danh.
  }
  return storagePersistedState.value
}

export function getOfflineDb(): Promise<IDBPDatabase<SmartFitnessOfflineSchema>> {
  if (!isOfflineDbSupported()) {
    return Promise.reject(new Error('Trình duyệt không hỗ trợ IndexedDB để lưu tạm nhật ký tập.'))
  }

  if (!dbPromise) {
    dbPromise = openDB<SmartFitnessOfflineSchema>(OFFLINE_DB_NAME, OFFLINE_DB_VERSION, {
      upgrade(db) {
        if (!db.objectStoreNames.contains(WORKOUT_SETS_QUEUE_STORE)) {
          const store = db.createObjectStore(WORKOUT_SETS_QUEUE_STORE, {
            keyPath: 'clientUuid',
          })
          store.createIndex('by-created-at', 'recordedAtIso')
          store.createIndex('by-synced', 'synced')
        }
        if (!db.objectStoreNames.contains(WEEKLY_WORKOUT_CACHE_STORE)) {
          db.createObjectStore(WEEKLY_WORKOUT_CACHE_STORE, {
            keyPath: 'cacheKey',
          })
        }
      },
    })
  }

  return dbPromise
}

export async function refreshPendingSetsCount(): Promise<number> {
  if (!isOfflineDbSupported()) {
    pendingSetsCountState.value = 0
    return 0
  }
  try {
    const db = await getOfflineDb()
    const count = await db.countFromIndex(WORKOUT_SETS_QUEUE_STORE, 'by-synced', 0)
    pendingSetsCountState.value = count
    return count
  } catch {
    return pendingSetsCountState.value
  }
}

export async function enqueueWorkoutSet(
  record: Omit<OfflineWorkoutSetRecord, 'synced'>,
): Promise<OfflineWorkoutSetRecord> {
  void ensurePersistentStorage()
  const db = await getOfflineDb()
  const entry: OfflineWorkoutSetRecord = {
    ...record,
    synced: 0,
  }
  await db.put(WORKOUT_SETS_QUEUE_STORE, entry)
  await refreshPendingSetsCount()
  return entry
}

export async function getPendingWorkoutSets(): Promise<OfflineWorkoutSetRecord[]> {
  const db = await getOfflineDb()
  const items = await db.getAllFromIndex(WORKOUT_SETS_QUEUE_STORE, 'by-synced', 0)
  pendingSetsCountState.value = items.length
  return items
}

export async function countPendingWorkoutSets(): Promise<number> {
  return refreshPendingSetsCount()
}

export async function markWorkoutSetSynced(clientUuid: string): Promise<void> {
  const db = await getOfflineDb()
  const existing = await db.get(WORKOUT_SETS_QUEUE_STORE, clientUuid)
  if (!existing) {
    await refreshPendingSetsCount()
    return
  }
  await db.put(WORKOUT_SETS_QUEUE_STORE, { ...existing, synced: 1 })
  await refreshPendingSetsCount()
}

export async function deleteWorkoutSet(clientUuid: string): Promise<void> {
  const db = await getOfflineDb()
  await db.delete(WORKOUT_SETS_QUEUE_STORE, clientUuid)
  await refreshPendingSetsCount()
}

export async function saveWeeklyWorkoutCache<T>(cacheKey: string, payload: T): Promise<void> {
  if (!isOfflineDbSupported()) {
    return
  }
  try {
    void ensurePersistentStorage()
    const db = await getOfflineDb()
    await db.put(WEEKLY_WORKOUT_CACHE_STORE, {
      cacheKey,
      updatedAtIso: new Date().toISOString(),
      payloadJson: JSON.stringify(payload),
    })
  } catch {
    // Bỏ qua lỗi ghi bộ đệm phụ.
  }
}

export async function loadWeeklyWorkoutCache<T>(cacheKey: string): Promise<T | null> {
  if (!isOfflineDbSupported()) {
    return null
  }
  try {
    const db = await getOfflineDb()
    const entry = await db.get(WEEKLY_WORKOUT_CACHE_STORE, cacheKey)
    if (!entry?.payloadJson) {
      return null
    }
    return JSON.parse(entry.payloadJson) as T
  } catch {
    return null
  }
}
