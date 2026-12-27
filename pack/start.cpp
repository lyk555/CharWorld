// CharWorld.exe of the package: opens main.mjs in the Windows Terminal of term\ with the node of runtime\, as play.cmd does with the node that is installed. CharWorld.exe [world]
#include <windows.h>
#include <shellapi.h>
#include <string>
using std::wstring;
static int sorry(const wchar_t*m){MessageBoxW(nullptr,m,L"字符世界 / CharWorld",MB_ICONWARNING);return 1;}
static bool there(const wstring&f){return GetFileAttributesW(f.c_str())!=INVALID_FILE_ATTRIBUTES;}
// (";" begins another tab for the terminal, unless a "\" stands before it)
static wstring quoted(const wstring&s){wstring o=L"\"";for(wchar_t c:s){if(c==L';')o+=L'\\';o+=c;}return o+L"\"";}
int WINAPI wWinMain(HINSTANCE,HINSTANCE,PWSTR,int){
  wchar_t me[32768];GetModuleFileNameW(nullptr,me,32768);wstring dir=me;dir.resize(dir.rfind(L'\\'));
  const wstring term=dir+L"\\term\\WindowsTerminal.exe",node=dir+L"\\runtime\\node.exe";
  if(!there(term)||!there(node)||!there(dir+L"\\main.mjs"))return sorry(L"文件不全。请先把整个 zip 解压出来，再从解压出来的文件夹里打开。\n\nSome files are missing. Extract the whole zip first, then open the game from the extracted folder.");
  HANDLE log=CreateFileW((dir+L"\\log.txt").c_str(),FILE_APPEND_DATA,FILE_SHARE_READ|FILE_SHARE_WRITE,nullptr,OPEN_ALWAYS,0,nullptr);
  if(log==INVALID_HANDLE_VALUE)return sorry(L"这个文件夹不能写，存不了世界。请把游戏挪到别的地方，比如桌面或者 D 盘，不要放在 Program Files 里。\n\nThis folder cannot be written to, so no world could be saved. Move the game somewhere else, not under Program Files.");
  CloseHandle(log);
  wstring line=quoted(term)+L" -F -d "+quoted(dir+L"\\.")+L" "+quoted(node)+L" main.mjs";int n=0;PWSTR*a=CommandLineToArgvW(GetCommandLineW(),&n);for(int i=1;i<n;i++)line+=L" "+quoted(a[i]);
  STARTUPINFOW s={sizeof s};PROCESS_INFORMATION p;if(!CreateProcessW(term.c_str(),&line[0],nullptr,nullptr,FALSE,0,nullptr,dir.c_str(),&s,&p))return sorry(L"自带的终端打不开。需要 64 位的 Windows 10（2004 以上）或 Windows 11。\n\nThe terminal could not be opened. 64-bit Windows 10 (2004 or later) or Windows 11 is needed.");
  CloseHandle(p.hThread);CloseHandle(p.hProcess);return 0;}
