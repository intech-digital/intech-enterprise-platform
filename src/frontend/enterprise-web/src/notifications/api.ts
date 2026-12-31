import {useQuery} from '@tanstack/react-query';
import {coreApi} from '../core-api';
import {useSession} from '../session';

export const notificationApi=<T,>(path:string,method='GET',body?:unknown,version?:number)=>coreApi<T>('/api/notifications'+path,method,body,version);
export function useNotificationQuery<T>(key:readonly unknown[],path:string,enabled=true,poll:number|false=false){
  const session=useSession();return useQuery({queryKey:['notifications',session.data?.user.id,...key],queryFn:()=>notificationApi<T>(path),enabled:!!session.data&&!session.data.user.mustChangePassword&&enabled,retry:false,refetchInterval:poll});
}
export interface InboxRow{id:string;category:string;code:string;createdAt:string;readAt:string|null;version:number;subject?:string|null}
export interface Page<T>{page:number;size:number;total:number;items:T[]}
export interface Status{status:{transport:string;workerEnabled:boolean;synthetic:boolean;externalPushAuthorized:boolean;physicalDeviceVerified:boolean};canManage:boolean}
export interface Device{id:string;name:string;pushEnabled:boolean;version:number;createdAt:string;revokedAt:string|null;revocationReason:string|null;currentBrowser:boolean;currentSession:boolean}
export interface Preferences{version:number;inboxEnabled:boolean;pushEnabled:boolean;categories:string[]}
export interface Delivery{id:string;deviceId:string;state:string;attemptCount:number;errorCode:string|null;nextAttemptAt:string;acceptedAt:string|null;version:number}
export interface Detail extends InboxRow{title:string;issueId:string;occurrence:number;conditionActive:boolean;resource:{resourceId:string;resourceKind:string;url:string};deliveries:Delivery[]}
export interface Policy{id:string;companyId:string;businessUnitId:string|null;enabled:boolean;pushEnabled:boolean;scanSeconds:number;categories:string[];roles:string[];initializedAt:string|null;nextScanAt:string|null;version:number}
export const categories=[['over','Chậm / quá hạn'],['due','Sắp đến hạn'],['stale','Đứng giai đoạn lâu'],['procurement','Kiểm soát mua hàng']] as const;
export const codeLabels:Record<string,string>={overdue_followup:'Công việc đã quá hạn',overdue_close:'Quá ngày chốt dự kiến',inactive:'Cơ hội chậm xử lý',due:'Công việc sắp đến hạn',stale:'Cơ hội đứng giai đoạn lâu',proc_proposal_submitted:'Đề xuất mua hàng chờ ký',proc_approval_assigned:'Hồ sơ mua hàng đến lượt ký',proc_approved:'Hồ sơ mua hàng đã duyệt',proc_rejected:'Hồ sơ mua hàng bị trả lại',proc_norm_approval:'Định mức chờ duyệt',proc_quotation_approval:'Bảng giá chờ duyệt',proc_catalog_approval:'Yêu cầu mã vật tư chờ duyệt',proc_payment_approval:'Đề nghị thanh toán chờ duyệt',proc_order_papers:'Chứng từ đơn hàng chờ bạn xác nhận',proc_order_returned:'Chứng từ đơn hàng bị trả lại'};
export const deliveryLabels:Record<string,string>={Pending:'Đang chờ',Processing:'Đang xử lý',Accepted:'Dịch vụ push đã chấp nhận',RetryScheduled:'Đã lên lịch thử lại',Failed:'Lỗi cuối',Ambiguous:'Chưa rõ kết quả',Cancelled:'Đã hủy',Expired:'Đăng ký đã hết hiệu lực'};
