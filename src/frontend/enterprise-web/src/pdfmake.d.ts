// The package ships no types. Only what approvalPdf.ts uses is declared.
declare module 'pdfmake/build/pdfmake' {
  const pdfMake: {
    addVirtualFileSystem(files: unknown): void;
    createPdf(definition: object): { getBlob(): Promise<Blob> };
  };
  export default pdfMake;
}
declare module 'pdfmake/build/vfs_fonts' {
  const files: unknown;
  export default files;
}
