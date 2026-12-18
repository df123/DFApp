import { http } from "@/utils/http";
import type { PagedRequestDto, PagedResultDto } from "../types/api";
import type {
  FileUploadInfoDto,
  CreateUpdateFileUploadInfoDto,
  CustomFileTypeDto
} from "../types/business";

// 文件上传 API
export class FileUploadApi {
  private baseUrl = "/api";

  // GET /api/app/file-upload-info
  async getFileUploadInfos(
    params?: PagedRequestDto
  ): Promise<PagedResultDto<FileUploadInfoDto>> {
    return http.get(`${this.baseUrl}/app/file-upload-info/paged`, { params });
  }

  // POST /api/app/file-upload-info
  async createFileUploadInfo(
    request: CreateUpdateFileUploadInfoDto
  ): Promise<FileUploadInfoDto> {
    return http.post(`${this.baseUrl}/app/file-upload-info`, { data: request });
  }

  // PUT /api/app/file-upload-info/{id}
  async updateFileUploadInfo(
    id: number,
    request: CreateUpdateFileUploadInfoDto
  ): Promise<FileUploadInfoDto> {
    return http.request("put", `${this.baseUrl}/app/file-upload-info/${id}`, {
      data: request
    });
  }

  // DELETE /api/app/file-upload-info/{id}
  async deleteFileUploadInfo(id: number): Promise<void> {
    return http.request("delete", `${this.baseUrl}/app/file-upload-info/${id}`);
  }

  // GET /api/app/file-upload-info/configuration
  async getCustomFileTypeConfig(
    configurationName?: string
  ): Promise<CustomFileTypeDto> {
    return http.get(`${this.baseUrl}/app/file-upload-info/configuration`, {
      params: { configurationName }
    });
  }

  // 文件上传辅助方法 (使用 FormData)
  async uploadFile(
    file: File,
    onProgress?: (progress: number) => void
  ): Promise<any> {
    const formData = new FormData();
    formData.append("file", file);

    // 计算文件 SHA1
    const fileSha1 = await this.calculateFileSHA1(file);

    const config = {
      headers: {
        "Content-Type": "multipart/form-data",
        FileSHA1: fileSha1 // 将SHA1值添加到请求头中
      },
      onUploadProgress: (progressEvent: any) => {
        if (onProgress && progressEvent.total) {
          const progress = Math.round(
            (progressEvent.loaded * 100) / progressEvent.total
          );
          onProgress(progress);
        }
      }
    };

    return http.request("post", `${this.baseUrl}/app/file-upload-info/upload`, {
      data: formData,
      ...config
    });
  }

  // 下载文件
  async downloadFile(id: number): Promise<string> {
    return `${window.location.origin}/api/app/file-upload-info/download?id=${id}`;
  }

  // 计算文件 SHA1（使用浏览器原生 Web Crypto API，无需 crypto-js）
  async calculateFileSHA1(file: File): Promise<string> {
    const buffer = await file.arrayBuffer();
    const hashBuffer = await crypto.subtle.digest("SHA-1", buffer);
    const hashArray = Array.from(new Uint8Array(hashBuffer));
    return hashArray.map(b => b.toString(16).padStart(2, "0")).join("");
  }

  // 获取 Cookie
  private getCookie(name: string): string | undefined {
    const cookieName = name + "=";
    const decodedCookie = decodeURIComponent(document.cookie);
    const cookieArray = decodedCookie.split(";");

    for (let i = 0; i < cookieArray.length; i++) {
      let cookie = cookieArray[i];
      while (cookie.charAt(0) === " ") {
        cookie = cookie.substring(1);
      }
      if (cookie.indexOf(cookieName) === 0) {
        return cookie.substring(cookieName.length, cookie.length);
      }
    }
    return undefined;
  }
}

// 导出实例
export const fileUploadApi = new FileUploadApi();

export default fileUploadApi;
