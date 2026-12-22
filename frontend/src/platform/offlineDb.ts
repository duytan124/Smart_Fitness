import { openDB, type DBSchema, type IDBPDatabase } from 'idb'

export const OFFLINE_DB_NAME = 'smart_fitness_offline' as const
export const OFFLINE_DB_VERSION = 1
export const WORKOUT_SETS_QUEUE_STORE = 'workout_sets_queue' as const

/**
 * Bản ghi hiệp tập/mức tạ lưu tạm ngoại tuyến.
 * QUAN TRỌNG: IndexedDB CHỈ dùng cho nhật ký hiệp tập/cân nặng/tạ ngoại tuyến.
 * TUYỆT ĐỐI KHÔNG lưu giao dịch thanh toán, đặt lịch PT hoặc check-in tại đây.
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

interface SmartFitnessOfflineSchema extends DBSchema {
  workout_sets_queue: {
    key: string
    value: OfflineWorkoutSetRecord
    indexes: {
      'by-created-at': string
      'by-synced': 0 | 1
    }
  }
}

let dbPromise: Promise<IDBPDatabase<SmartFitnessOfflineSchema>> | null = null

export function isOfflineDbSupported(): boolean {
  return typeof indexedDB !== 'undefined'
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
      },
    })
  }

  return dbPromise
}

export async function enqueueWorkoutSet(
  record: Omit<OfflineWorkoutSetRecord, 'synced'>,
): Promise<OfflineWorkoutSetRecord> {
  const db = await getOfflineDb()
  const entry: OfflineWorkoutSetRecord = {
    ...record,
    synced: 0,
  }
  await db.put(WORKOUT_SETS_QUEUE_STORE, entry)
  return entry
}

export async function getPendingWorkoutSets(): Promise<OfflineWorkoutSetRecord[]> {
  const db = await getOfflineDb()
  return db.getAllFromIndex(WORKOUT_SETS_QUEUE_STORE, 'by-synced', 0)
}

export async function countPendingWorkoutSets(): Promise<number> {
  const db = await getOfflineDb()
  return db.countFromIndex(WORKOUT_SETS_QUEUE_STORE, 'by-synced', 0)
}

export async function markWorkoutSetSynced(clientUuid: string): Promise<void> {
  const db = await getOfflineDb()
  const existing = await db.get(WORKOUT_SETS_QUEUE_STORE, clientUuid)
  if (!existing) {
    return
  }
  await db.put(WORKOUT_SETS_QUEUE_STORE, { ...existing, synced: 1 })
}

export async function deleteWorkoutSet(clientUuid: string): Promise<void> {
  const db = await getOfflineDb()
  await db.delete(WORKOUT_SETS_QUEUE_STORE, clientUuid)
}
