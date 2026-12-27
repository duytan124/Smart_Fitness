import { createRouter, createWebHistory, type RouteRecordRaw } from 'vue-router'
import { USER_ROLES, homeRouteForRole, useAuthStore, type UserRole } from '@/stores/auth'

const AdminLayout = () => import('@/layouts/AdminLayout.vue')
const MemberLayout = () => import('@/layouts/MemberLayout.vue')
const PtLayout = () => import('@/layouts/PtLayout.vue')
const StaffLayout = () => import('@/layouts/StaffLayout.vue')
const InstallPwaView = () => import('@/modules/m0-shell/InstallPwaView.vue')
const PtOverviewView = () => import('@/modules/m0-shell/PtOverviewView.vue')
const StaffOverviewView = () => import('@/modules/m0-shell/StaffOverviewView.vue')
const PtMembersView = () => import('@/modules/m4-booking/PtMembersView.vue')
const AdminMembersView = () => import('@/modules/m1-auth/AdminMembersView.vue')
const ForgotPasswordView = () => import('@/modules/m1-auth/ForgotPasswordView.vue')
const LoginView = () => import('@/modules/m1-auth/LoginView.vue')
const RegisterView = () => import('@/modules/m1-auth/RegisterView.vue')
const AdminStaffPtView = () => import('@/modules/m1-profiles/AdminStaffPtView.vue')
const MemberProfileView = () => import('@/modules/m1-profiles/MemberProfileView.vue')
const AdminPlansView = () => import('@/modules/m2-billing/AdminPlansView.vue')
const MemberPlansView = () => import('@/modules/m2-billing/MemberPlansView.vue')
const PaymentReturnView = () => import('@/modules/m2-billing/PaymentReturnView.vue')
const StaffCashierView = () => import('@/modules/m2-billing/StaffCashierView.vue')
const StaffFreezeView = () => import('@/modules/m2-billing/StaffFreezeView.vue')
const StaffReconciliationView = () => import('@/modules/m2-billing/StaffReconciliationView.vue')
const MemberCheckinView = () => import('@/modules/m3-checkin/MemberCheckinView.vue')
const StaffCheckinView = () => import('@/modules/m3-checkin/StaffCheckinView.vue')
const AdminPayrollView = () => import('@/modules/m4-booking/AdminPayrollView.vue')
const MemberBookingView = () => import('@/modules/m4-booking/MemberBookingView.vue')
const PtEarningsView = () => import('@/modules/m4-booking/PtEarningsView.vue')
const PtScheduleView = () => import('@/modules/m4-booking/PtScheduleView.vue')
const AdminEquipmentView = () => import('@/modules/m5-library/AdminEquipmentView.vue')
const EquipmentScannerView = () => import('@/modules/m5-library/EquipmentScannerView.vue')
const MemberWorkoutPlayerView = () => import('@/modules/m6-workout/MemberWorkoutPlayerView.vue')
const PtWorkoutPlansView = () => import('@/modules/m6-workout/PtWorkoutPlansView.vue')
const DirectChatView = () => import('@/modules/m7-ai/DirectChatView.vue')
const MemberNutritionView = () => import('@/modules/m7-ai/MemberNutritionView.vue')
const AdminDashboardView = () => import('@/modules/m8-admin/AdminDashboardView.vue')
const MemberTodayView = () => import('@/modules/member-pwa/MemberTodayView.vue')
const MemberScheduleView = () => import('@/modules/member-pwa/MemberScheduleView.vue')
const MemberToolsView = () => import('@/modules/member-pwa/MemberToolsView.vue')
const MemberMealPlanView = () => import('@/modules/member-pwa/MemberMealPlanView.vue')
const MemberMeView = () => import('@/modules/member-pwa/MemberMeView.vue')
const MemberNotificationsView = () =>
  import('@/modules/member-pwa/MemberNotificationsView.vue')
const MemberExerciseLibraryView = () =>
  import('@/modules/member-pwa/MemberExerciseLibraryView.vue')

declare module 'vue-router' {
  interface RouteMeta {
    title?: string
    roleLabel?: string
    description?: string
    requiresAuth?: boolean
    roles?: UserRole[]
  }
}

const routes: RouteRecordRaw[] = [
  {
    path: '/',
    redirect: () => {
      const authStore = useAuthStore()
      return authStore.isAuthenticated && authStore.user
        ? homeRouteForRole(authStore.user.role)
        : '/login'
    },
  },
  {
    path: '/login',
    name: 'login',
    component: LoginView,
    meta: {
      title: 'Đăng nhập',
      requiresAuth: false,
    },
  },
  {
    path: '/register',
    name: 'register',
    component: RegisterView,
    meta: {
      title: 'Đăng ký hội viên',
      requiresAuth: false,
    },
  },
  {
    path: '/forgot-password',
    name: 'forgot-password',
    component: ForgotPasswordView,
    meta: {
      title: 'Quên mật khẩu',
      requiresAuth: false,
    },
  },
  {
    path: '/install',
    name: 'install-pwa',
    component: InstallPwaView,
    meta: {
      title: 'Cài đặt ứng dụng PWA',
      requiresAuth: false,
    },
  },
  {
    path: '/payment/vnpay-return',
    name: 'vnpay-return',
    component: PaymentReturnView,
    meta: {
      title: 'Kết quả thanh toán VNPay',
      requiresAuth: false,
    },
  },
  {
    path: '/equipment/scan',
    name: 'equipment-scan',
    component: EquipmentScannerView,
    meta: {
      title: 'Quét QR thiết bị',
      requiresAuth: true,
      roles: [USER_ROLES.Member, USER_ROLES.PT, USER_ROLES.Staff, USER_ROLES.Admin],
    },
  },
  {
    path: '/admin',
    component: AdminLayout,
    meta: {
      roleLabel: 'Quản trị viên (Admin)',
      roles: [USER_ROLES.Admin],
      requiresAuth: true,
    },
    children: [
      {
        path: '',
        name: 'admin-overview',
        component: AdminDashboardView,
        meta: {
          title: 'Tổng quan',
          roleLabel: 'Quản trị viên (Admin)',
          description:
            'Bảng điều khiển KPI doanh thu thực thu, mật độ giờ cao điểm, tỷ lệ gia hạn, xuất báo cáo và cảnh báo nguy cơ bỏ tập Rule-based (M8).',
        },
      },
      {
        path: 'members',
        name: 'admin-members',
        component: AdminMembersView,
        meta: {
          title: 'Hội viên',
          roleLabel: 'Quản trị viên (Admin)',
          description: 'Quản lý danh sách hội viên và khóa/mở tài khoản.',
        },
      },
      {
        path: 'staff',
        name: 'admin-staff',
        component: AdminStaffPtView,
        meta: {
          title: 'Nhân sự',
          roleLabel: 'Quản trị viên (Admin)',
          description: 'Quản lý tài khoản lễ tân và huấn luyện viên cùng cấu hình lương/hoa hồng (M1).',
        },
      },
      {
        path: 'plans',
        name: 'admin-plans',
        component: AdminPlansView,
        meta: {
          title: 'Gói tập',
          roleLabel: 'Quản trị viên (Admin)',
          description: 'Quản lý gói hội viên, gói PT và mã khuyến mãi (M2).',
        },
      },
      {
        path: 'equipment',
        name: 'admin-equipment',
        component: AdminEquipmentView,
        meta: {
          title: 'Thiết bị',
          roleLabel: 'Quản trị viên (Admin)',
          description: 'Danh mục máy tập, nhật ký bảo trì và in mã QR tĩnh (M5).',
        },
      },
      {
        path: 'payroll',
        name: 'admin-payroll',
        component: AdminPayrollView,
        meta: {
          title: 'Bảng lương',
          roleLabel: 'Quản trị viên (Admin)',
          description: 'Chốt kỳ bảng lương PT hàng tháng, hoa hồng thực thu và sổ vi phạm (M4).',
        },
      },
    ],
  },
  {
    path: '/staff',
    component: StaffLayout,
    meta: {
      roleLabel: 'Lễ tân (Staff)',
      roles: [USER_ROLES.Staff],
      requiresAuth: true,
    },
    children: [
      {
        path: '',
        name: 'staff-overview',
        component: StaffOverviewView,
        meta: {
          title: 'Quầy lễ tân',
          roleLabel: 'Lễ tân (Staff)',
          description:
            'Trung tâm vận hành quầy lễ tân: quét QR động, thu tiền mặt, bảo lưu và đối soát cuối ngày.',
        },
      },
      {
        path: 'check-in',
        name: 'staff-check-in',
        component: StaffCheckinView,
        meta: {
          title: 'Check-in QR',
          roleLabel: 'Lễ tân (Staff)',
          description: 'Quét mã QR động của hội viên bằng webcam, phản hồi xanh/đỏ nhanh (M3).',
        },
      },
      {
        path: 'cashier',
        name: 'staff-cashier',
        component: StaffCashierView,
        meta: {
          title: 'Quầy thu',
          roleLabel: 'Lễ tân (Staff)',
          description: 'Lập phiếu thu tiền mặt cho gói tập hội viên và gói PT tại quầy (M2).',
        },
      },
      {
        path: 'freeze',
        name: 'staff-freeze',
        component: StaffFreezeView,
        meta: {
          title: 'Bảo lưu',
          roleLabel: 'Lễ tân (Staff)',
          description: 'Xử lý bảo lưu gói hội viên đủ điều kiện, mở lại sớm và đổi PT phụ trách (M2).',
        },
      },
      {
        path: 'reconciliation',
        name: 'staff-reconciliation',
        component: StaffReconciliationView,
        meta: {
          title: 'Đối soát ngày',
          roleLabel: 'Lễ tân (Staff)',
          description: 'Tổng hợp phiếu thu tiền mặt theo ca/ngày và đối chiếu chứng từ (M2).',
        },
      },
    ],
  },
  {
    path: '/pt',
    component: PtLayout,
    meta: {
      roleLabel: 'Huấn luyện viên (PT)',
      roles: [USER_ROLES.PT],
      requiresAuth: true,
    },
    children: [
      {
        path: '',
        name: 'pt-overview',
        component: PtOverviewView,
        meta: {
          title: 'Tổng quan PT',
          roleLabel: 'Huấn luyện viên (PT)',
          description:
            'Theo dõi lịch dạy 120 phút, hội viên đang phụ trách, giáo án và thu nhập trong tháng.',
        },
      },
      {
        path: 'schedule',
        name: 'pt-schedule',
        component: PtScheduleView,
        meta: {
          title: 'Lịch dạy',
          roleLabel: 'Huấn luyện viên (PT)',
          description: 'Quản lý khung rảnh hàng tuần, khung bận đột xuất và duyệt ca dạy 120 phút (M4).',
        },
      },
      {
        path: 'members',
        name: 'pt-members',
        component: PtMembersView,
        meta: {
          title: 'Hội viên',
          roleLabel: 'Huấn luyện viên (PT)',
          description: 'Xem hồ sơ thể trạng và cảnh báo chấn thương của hội viên được phân công (M1/M4).',
        },
      },
      {
        path: 'plans',
        name: 'pt-plans',
        component: PtWorkoutPlansView,
        meta: {
          title: 'Giáo án',
          roleLabel: 'Huấn luyện viên (PT)',
          description: 'Soạn giáo án tập luyện và duyệt giáo án trích xuất từ tài liệu DOCX/PDF (M6).',
        },
      },
      {
        path: 'chat',
        name: 'pt-chat',
        component: DirectChatView,
        meta: {
          title: 'Chat',
          roleLabel: 'Huấn luyện viên (PT)',
          description: 'Trao đổi trực tiếp thời gian thực với hội viên qua SignalR (M7).',
        },
      },
      {
        path: 'earnings',
        name: 'pt-earnings',
        component: PtEarningsView,
        meta: {
          title: 'Thu nhập',
          roleLabel: 'Huấn luyện viên (PT)',
          description: 'Xem đơn giá buổi dạy, hoa hồng thực thu và lịch sử chốt kỳ (M4).',
        },
      },
    ],
  },
  {
    path: '/member',
    component: MemberLayout,
    meta: {
      roleLabel: 'Hội viên (Member)',
      roles: [USER_ROLES.Member],
      requiresAuth: true,
    },
    children: [
      {
        path: '',
        name: 'member-home',
        component: MemberTodayView,
        meta: {
          title: 'Hôm nay',
          roleLabel: 'Hội viên (Member)',
          description:
            'Buổi tập hôm nay, lịch tuần, tóm tắt dinh dưỡng, chuỗi ngày tập (Streak) và giãn cơ nhanh.',
        },
      },
      {
        path: 'workouts',
        name: 'member-workouts',
        component: MemberScheduleView,
        meta: {
          title: 'Lịch tập',
          roleLabel: 'Hội viên (Member)',
          description:
            'Lịch tập theo tuần, đổi bài an toàn, đồng hồ nghỉ thời gian thực và lưu hiệp tập ngoại tuyến IndexedDB.',
        },
      },
      {
        path: 'tools',
        name: 'member-tools',
        component: MemberToolsView,
        meta: {
          title: 'Công cụ',
          roleLabel: 'Hội viên (Member)',
          description:
            'Thư viện bài tập, giãn cơ, Timer/Tabata, đếm tempo, 1RM, TDEE/BMI và kết nối Strava Web OAuth.',
        },
      },
      {
        path: 'exercises',
        name: 'member-exercises',
        component: MemberExerciseLibraryView,
        meta: {
          title: 'Thư viện bài tập',
          roleLabel: 'Hội viên (Member)',
          description:
            'Tra cứu thư viện bài tập với bộ lọc Chỉ bài tôi làm được (tránh chấn thương & máy bảo trì).',
        },
      },
      {
        path: 'check-in',
        name: 'member-check-in',
        component: MemberCheckinView,
        meta: {
          title: 'QR Check-in',
          roleLabel: 'Hội viên (Member)',
          description: 'Hiển thị mã QR động dùng một lần có thời hạn ngắn để vào cửa phòng tập (M3).',
        },
      },
      {
        path: 'nutrition',
        name: 'member-nutrition',
        component: MemberMealPlanView,
        meta: {
          title: 'Thực đơn',
          roleLabel: 'Hội viên (Member)',
          description:
            'Định mức Calo/Macro, chụp bữa ăn có nén ảnh, theo dõi nước uống và Nhắc uống Web Push từ máy chủ.',
        },
      },
      {
        path: 'ai-nutrition',
        name: 'member-ai-nutrition',
        component: MemberNutritionView,
        meta: {
          title: 'Trợ lý AI & Lộ trình',
          roleLabel: 'Hội viên (Member)',
          description:
            'Lộ trình gợi ý AI, trợ lý hỏi đáp RAG phân tầng và chi tiết nhật ký dinh dưỡng (M7).',
        },
      },
      {
        path: 'profile',
        name: 'member-profile',
        component: MemberMeView,
        meta: {
          title: 'Tiến độ & Hồ sơ',
          roleLabel: 'Hội viên (Member)',
          description:
            'Tổng buổi, khối lượng 8 tuần, chuỗi tập, kỷ lục cá nhân, báo cáo PDF và cài đặt PWA.',
        },
      },
      {
        path: 'account',
        name: 'member-account',
        component: MemberProfileView,
        meta: {
          title: 'Chỉ số & Chấn thương',
          roleLabel: 'Hội viên (Member)',
          description:
            'Quản lý thông tin cá nhân, chỉ số thể trạng và danh sách chấn thương (M1).',
        },
      },
      {
        path: 'workout-player',
        name: 'member-workout-player',
        component: MemberWorkoutPlayerView,
        meta: {
          title: 'Trình tập chi tiết',
          roleLabel: 'Hội viên (Member)',
          description:
            'Trình tập mở rộng và xử lý xung đột đồng bộ ngoại tuyến IndexedDB (M6).',
        },
      },
      {
        path: 'plans',
        name: 'member-plans',
        component: MemberPlansView,
        meta: {
          title: 'Gói tập & Khuyến mãi',
          roleLabel: 'Hội viên (Member)',
          description:
            'Xem gói hội viên/PT hiện tại, lịch sử đăng ký, danh sách gói đang mở bán và áp thử mã khuyến mãi.',
        },
      },
      {
        path: 'bookings',
        name: 'member-bookings',
        component: MemberBookingView,
        meta: {
          title: 'Đặt lịch PT',
          roleLabel: 'Hội viên (Member)',
          description:
            'Xem lịch trống của huấn luyện viên phụ trách và đặt buổi tập PT cố định 120 phút (M4).',
        },
      },
      {
        path: 'chat',
        name: 'member-chat',
        component: DirectChatView,
        meta: {
          title: 'Chat với PT',
          roleLabel: 'Hội viên (Member)',
          description:
            'Trao đổi trực tiếp thời gian thực với huấn luyện viên phụ trách qua SignalR (M7).',
        },
      },
      {
        path: 'notifications',
        name: 'member-notifications',
        component: MemberNotificationsView,
        meta: {
          title: 'Thông báo',
          roleLabel: 'Hội viên (Member)',
          description: 'Danh sách thông báo cập nhật gói tập, lịch hẹn PT và ưu đãi hội viên.',
        },
      },
    ],
  },
  {
    path: '/:pathMatch(.*)*',
    redirect: '/',
  },
]

const router = createRouter({
  history: createWebHistory(import.meta.env.BASE_URL),
  routes,
  scrollBehavior() {
    return { top: 0 }
  },
})

router.beforeEach((to) => {
  const requiresAuth = to.matched.some((record) => record.meta.requiresAuth === true)
  const requiredRoles = to.matched.flatMap((record) => record.meta.roles ?? [])

  if (requiresAuth) {
    const authStore = useAuthStore()
    if (!authStore.isAuthenticated || !authStore.user) {
      return { path: '/login', query: { redirect: to.fullPath } }
    }
    if (requiredRoles.length > 0 && !requiredRoles.includes(authStore.user.role)) {
      return { path: homeRouteForRole(authStore.user.role) }
    }
  }

  return true
})

router.afterEach((to) => {
  if (typeof document === 'undefined') {
    return
  }
  const title = typeof to.meta.title === 'string' ? to.meta.title : ''
  document.title = title ? `${title} · Smart Fitness` : 'Smart Fitness'
})

export default router
