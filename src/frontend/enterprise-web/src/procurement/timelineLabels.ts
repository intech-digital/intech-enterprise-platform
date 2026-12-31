export const stages = {
  SignProposal: 'Trình ký đề xuất',
  Resubmit: 'Sửa và trình lại',
  AssignBuyer: 'Phân công mua hàng',
  CompareSuppliers: 'Hỏi giá, so sánh NCC',
  ApprovePrices: 'Ký duyệt giá',
  PlaceOrder: 'Đặt hàng',
  AwaitDelivery: 'Chờ giao hàng',
  ConfirmReceipt: 'Xác nhận nhận hàng',
  Complete: 'Đã nhận đủ hàng',
};

export const timelineStatuses = {
  OnTime: ['Đảm bảo tiến độ', 'success'],
  Risk: ['Nguy cơ chậm', 'warning'],
  Late: ['Chậm tiến độ', 'error'],
} as const;

export interface TimelineItem {
  id: string;
  projectId: string;
  projectName: string;
  projectCode?: string | null;
  author: string | null;
  buyers: string[];
  workflow: string;
  number: string | null;
  revisionId: string;
  businessDate: string | null;
  stage: keyof typeof stages;
  status: keyof typeof timelineStatuses;
  lineCount: number;
  deliveredCount: number;
  overdueCount?: number;
  neededOn: string | null;
  engineerName?: string | null;
  engineerPhone?: string | null;
  deliveryAddress?: string | null;
}
